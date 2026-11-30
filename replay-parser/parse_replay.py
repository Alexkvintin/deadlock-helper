"""Convert a completed Deadlock recording to the Helper replay interchange format."""

import bz2
from bisect import bisect_right
import json
import math
import os
from pathlib import Path
import re
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parent / 'packages'))
import boon
import zstandard


def report(stage):
    print(stage, flush=True)


def unpack(source, target):
    with source.open('rb') as raw:
        signature = raw.read(8)
        raw.seek(0)
        if signature == b'PBDEMS2\0':
            return source
        if signature[:4] == b'\x28\xb5\x2f\xfd':
            stream = zstandard.ZstdDecompressor(max_window_size=128 * 1024 * 1024).stream_reader(raw)
        elif signature[:3] == b'BZh':
            stream = bz2.BZ2File(raw)
        else:
            raise ValueError('Unrecognized demo format')
        total = 0
        with stream, target.open('wb') as out:
            while block := stream.read(1024 * 1024):
                total += len(block)
                if total > 2 * 1024**3:
                    raise ValueError('Unpacked demo exceeds limit')
                out.write(block)
    return target


def coordinates(row):
    x, y = row.get('x'), row.get('y')
    if x is None or y is None or not all(math.isfinite(v) and abs(v) <= 65536 for v in (x, y)):
        return [None, None]
    return [round(x, 1), round(y, 1)]


def account(value):
    return value - 76561197960265728 if value and value > 76561197960265728 else value


def parse(source, match, destination, online):
    with tempfile.TemporaryDirectory(dir=destination.parent, ignore_cleanup_errors=True) as temp:
        report('unpack')
        path = unpack(source, Path(temp) / 'match.dem')
        with path.open('rb') as file:
            header = file.read(4096)
        version = re.search(rb'/citadel_v([0-9]{4,5})/citadel', header)
        build = int(version[1]) if version else 0
        demo = boon.Demo(str(path), preload=False)
        if demo.match_id != match:
            report('wrong-match')
            return 3
        if demo.game_over_tick is None or demo.game_start_tick is None:
            report('unfinished')
            return 4
        duration = math.ceil(demo.tick_to_match_seconds(demo.game_over_tick))
        if not 0 < duration <= 14400:
            raise ValueError('Unrecognized regulation clock')

        coverage = []
        events = []
        states = {}
        heroes = {}
        counts = {}
        for row in demo.players.to_dicts():
            hero, team, aid = row['hero_id'], row['team_num'], account(row['steam_id'])
            if hero and aid and team in (2, 3):
                heroes[(aid, hero)] = team
                counts[hero] = counts.get(hero, 0) + 1

        def second(tick):
            if tick is None or tick > demo.game_over_tick:
                return None
            t = demo.tick_to_match_seconds(tick)
            if t is None or t < -.04 or t > duration:
                return None
            return max(0, int(t))

        def event(t, kind, actor=0, target=0, row=None, item=0, value=None, name='', key='', evidence=0):
            if t is not None:
                x, y = coordinates(row or {})
                events.append([t, kind, actor if counts.get(actor) == 1 else 0,
                               target if counts.get(target) == 1 else 0, x, y, item, value, name, key, evidence])

        def state(row, category, kind='', status=0):
            t = second(row['tick'])
            x, y = coordinates(row)
            if t is None or x is None:
                return '', None
            key = f"{category}:{row['entity_id']}:{row.get('entity_serial', 0)}"
            track = states.setdefault(key, [category, kind, {}])[2]
            track[t] = [t, x, y, row.get('health'), row.get('max_health'), status]
            return key, t

        report('events')
        requested = ('neutrals', 'damage', 'sinners_sacrifice', 'kills', 'objectives', 'abilities',
                     'ability_upgrades', 'item_purchases', 'urn')
        demo.load(*requested)
        coverage.extend(requested)
        neutral_history = {}
        for row in demo.neutrals.iter_rows(named=True):
            key, t = state(row, 'neutral', status=1 if row['health'] == 0 else 0)
            if t is not None:
                neutral_history.setdefault(row['entity_id'], []).append((row['tick'], row))
        neutral_ticks = {entity: [tick for tick, _ in rows] for entity, rows in neutral_history.items()}
        neutral_hits = {}
        possible_deaths = {}
        for hit in demo.damage.iter_rows(named=True):
            entity = hit['victim_entity_id']
            if entity not in neutral_history or hit['victim_hero_id'] or hit['damage'] <= 0 or hit['victim_class'] != 6:
                continue
            tick = hit['tick']
            i = bisect_right(neutral_ticks[entity], tick) - 1
            if i < 0 or tick - neutral_ticks[entity][i] > 2 * demo.tick_rate:
                continue
            prior = neutral_history[entity][i][1]
            t = second(tick)
            hero = hit['attacker_hero_id']
            if hero and t is not None:
                damage, location = neutral_hits.get((t, hero, entity), (0, prior))
                neutral_hits[t, hero, entity] = (damage + hit['damage'], location)
            # The damage packet's post-hit-health field is zero for ordinary nonlethal neutral hits.
            # Use pre-hit observed health, one sufficient hit and a gap in subsequent observations.
            if (prior['tick'] < tick and tick - prior['tick'] <= demo.tick_rate
                    and 0 < prior['health'] <= hit['damage']
                    and (i + 1 == len(neutral_ticks[entity]) or neutral_ticks[entity][i + 1] - tick > 2 * demo.tick_rate)):
                possible_deaths.setdefault((entity, i), (tick, prior))
        for (t, hero, entity), (damage, row) in neutral_hits.items():
            event(t, 'neutral_hit', hero, row=row, value=damage, key=f'neutral:{entity}:0', evidence=1)
        for (entity, _), (tick, prior) in possible_deaths.items():
            key, t = state({**prior, 'tick': tick, 'health': None}, 'neutral', status=2)
            event(t, 'neutral_lost', row=prior, key=key, evidence=1)
        spent_machines = set()
        for row in demo.sinners_sacrifice.iter_rows(named=True):
            kind = row['event']
            key, t = state(row, 'sinner', status=1 if row['health'] == 1 else 0)
            event(t, 'sinner_' + kind, row.get('attacker_hero_id'), row=row,
                  value=row['damage'] if kind == 'hit' else None, key=key)
            if kind in ('spawned', 'reset'):
                spent_machines.discard(key)
            if row['health'] == 1 and key not in spent_machines:
                spent_machines.add(key)
                event(t, 'sinner_spent', row=row, key=key, evidence=1)
        dead_objectives = set()
        for row in demo.objectives.iter_rows(named=True):
            key, t = state(row, 'objective', row['objective_type'], status=1 if row['health'] == 0 else 0)
            if row['health'] == 0 and key not in dead_objectives:
                dead_objectives.add(key)
                event(t, 'objective_zero', row=row, name=row['objective_type'], key=key, evidence=1)
            elif row['health'] and row['health'] > 0:
                dead_objectives.discard(key)
        for row in demo.kills.iter_rows(named=True):
            t = second(row['tick'])
            actor, victim = row['attacker_hero_id'], row['victim_hero_id']
            event(t, 'kill', actor, victim)
            for assister in row['assister_hero_ids'] or []:
                event(t, 'assist', assister, victim)
        for row in demo.abilities.iter_rows(named=True):
            event(second(row['tick']), 'ability', row['hero_id'], name=row['ability'])
        for row in demo.ability_upgrades.iter_rows(named=True):
            event(second(row['tick']), 'upgrade', row['hero_id'], item=row.get('ability_id') or 0,
                  value=row.get('tier'), name=row.get('ability') or '')
        for row in demo.urn.iter_rows(named=True):
            event(second(row['tick']), 'urn', row['hero_id'], row=row, name=row['event'])
        by_account = {aid: hero for aid, hero in heroes}
        for row in demo._item_purchases.iter_rows(named=True):
            aid = account(row.get('steam_id'))
            change = row.get('change')
            if change in ('purchased', 'sold'):
                event(second(row['tick']), 'sale' if change == 'sold' else 'purchase',
                      by_account.get(aid, 0), item=row.get('ability_id') or 0)

        report('catalog')
        # Catalog resolution is exact-build only. Each build has its own directory (set by this worker).
        if build:
            boon.data.BOON_DATA_DIR = Path(os.environ['BOON_DATA_DIR']) / str(build)
            try:
                if online:
                    boon.data.update(str(build))
                versions = boon.data.local_versions()
                if any(str(v.get('client_version')) == str(build) for v in versions):
                    # Boon 0.19's dataset loader calls update() without a build for stat IDs.
                    # Bind both catalog callbacks to the recorded version for this worker.
                    update, names = boon.data.update, boon.breakable_names
                    boon.data.update = lambda version=None, **kw: update(str(build) if version is None else version, **kw)
                    boon.breakable_names = lambda version=None: names(str(build) if version is None else version)
                    try:
                        demo.load('breakables', 'stat_modifier_events', 'active_modifiers')
                    finally:
                        boon.data.update, boon.breakable_names = update, names
                    coverage.extend(('breakables', 'stat_modifier_events', 'active_modifiers'))
                    with boon.data.catalog_path('misc', str(build)).open(encoding='utf-8') as file:
                        misc = json.load(file)['records']
                    buff_props = {r['misc_name'] for r in misc if (r.get('definition') or {}).get('m_eRollType') == 'ECitadelRandomRoll_BreakablePowerupPickup'}
                    for row in demo.breakables.iter_rows(named=True):
                        name = row['subclass_name']
                        category = 'buff' if name in buff_props else 'breakable'
                        key, t = state(row, category, name, status=1)
                        event(t, category + '_broken', row=row, name=name, key=key, evidence=1)
                    for row in demo.stat_modifier_events.iter_rows(named=True):
                        event(second(row['tick']), 'bonus', row['hero_id'], value=row['amount'], name=row['stat_type'], evidence=1)
                    with boon.data.catalog_path('modifiers', str(build)).open(encoding='utf-8') as file:
                        modifiers = json.load(file)['records']
                    allowed = {'casting_powerup_pickup', 'survival_powerup_pickup', 'movement_powerup_pickup',
                               'gun_powerup_pickup', 'souls_powerup_pickup_modifier', 'rejuv_effects'}
                    names = {}
                    for record in modifiers:
                        if record['modifier_name'] in allowed:
                            for key in ('modifier_id', 'qualified_modifier_id'):
                                if record.get(key):
                                    names[record[key]] = record['modifier_name']
                    for row in demo.active_modifiers.iter_rows(named=True):
                        name = names.get(row['modifier_id'])
                        if name:
                            event(second(row['tick']), 'modifier', row['hero_id'], name=name + ': ' + row['event'])
            except boon.data.DataError:
                pass

        report('players')
        samples = {}
        fields = ('tick', 'steam_id', 'hero_id', 'x', 'y', 'health', 'max_health', 'souls', 'gold_net_worth',
                  'is_alive', 'kills', 'deaths', 'assists', 'upgrade_ids', 'last_spawn_time')
        frame = demo.snapshots(seconds=1.0).select(*fields)
        for row in frame.iter_rows(named=True):
            aid = account(row['steam_id'])
            hero = row['hero_id']
            team = heroes.get((aid, hero))
            t = second(row['tick'])
            if t is None or team is None:
                continue
            x, y = coordinates(row)
            rows = samples.setdefault((aid, hero, team), {})
            rows[t] = [t, x, y, row['health'], row['max_health'], row['souls'], row['gold_net_worth'], row['is_alive'],
                       row['kills'], row['deaths'], row['assists'], row['upgrade_ids'], row['last_spawn_time']]
        for (aid, hero, team), timeline in samples.items():
            prev = None
            for row in timeline.values():
                if (prev is not None and row[7] is True and prev[12] is not None and row[12] is not None
                        and row[12] > prev[12]):
                    event(row[0], 'respawn', hero, row={'x': row[1], 'y': row[2]}, evidence=1)
                prev = row
        coverage.append('player_ticks')
        if not samples:
            raise ValueError('No verified player samples')
        result = {'Version': 2, 'Match': match, 'Build': build, 'Duration': duration, 'Coverage': sorted(set(coverage)),
                  'Players': [[aid, hero, team, [row[:12] for row in rows.values()]] for (aid, hero, team), rows in samples.items()],
                  'Objects': [[key, kind, label, list(rows.values())] for key, (kind, label, rows) in states.items()],
                  'Events': sorted(events, key=lambda row: row[0])}
        report('index')
        with destination.open('w', encoding='utf-8') as file:
            json.dump(result, file, separators=(',', ':'), allow_nan=False)
    return 0


if __name__ == '__main__':
    try:
        sys.exit(parse(Path(sys.argv[1]), int(sys.argv[2]), Path(sys.argv[3]), sys.argv[4] == 'online'))
    except Exception as error:
        print(f'parser-error: {type(error).__name__}: {error}', file=sys.stderr, flush=True)
        sys.exit(2)
