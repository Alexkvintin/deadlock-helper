using System;
using System.Collections.Generic;
using System.Linq;

namespace DeadlockOverlay {
    internal sealed class CounterThreat {
        public string HealingItem;
        public bool HighHealing;
        public string Signature { get { return (HighHealing ? "healing:" : "") + HealingItem; } }
    }

    internal static class AutomaticCounters {
        internal static Dictionary<string,CounterThreat> Observe(CounterContext context,HelperSource source,double? seconds) {
            var threats = new Dictionary<string,CounterThreat>();
            foreach(var entry in context.LiveOpponents) {
                var opponent = entry.Value;
                var item = (opponent.LiveItems ?? new long[0]).FirstOrDefault(source.HasHealingItem);
                // Use sustained observed recovery only after there is a usable match interval.
                bool highHealing = seconds >= 480 && opponent.Healing >= 250 * (seconds.Value / 60);
                if(item > 0 || highHealing) threats.Add(entry.Key,new CounterThreat { HealingItem=source.ItemName(item),HighHealing=highHealing });
            }
            return threats;
        }

        internal static ItemSuggestion[] ForEnemy(HelperSource source,CounterContext context,Player enemy,ISet<long> owned,CounterThreat threat) {
            var recommendations = source.Rank(Hero(enemy),Hero(context.Focus),context.Phase,owned,context.Souls,24);
            var result = new List<ItemSuggestion>();
            foreach(var recommendation in recommendations) {
                bool antiHealing = source.IsHealingCounter(recommendation);
                if(antiHealing && threat==null) continue;
                if(source.NeedsObservedBuild(Hero(enemy),recommendation.Name)) continue;
                var item = Suggest(recommendation,enemy,context.Souls);
                if(antiHealing) {
                    item.EvidenceBacked = true;
                    string reason = !string.IsNullOrEmpty(threat.HealingItem)
                        ? L.Choose("Healing item observed: ","Замечен предмет лечения: ") + threat.HealingItem
                        : L.Choose("Sustained healing in live totals","Высокое лечение по текущей статистике");
                    item.Why = reason + ". " + item.Why;
                }
                result.Add(item);
            }
            return result.ToArray();
        }

        internal static ItemSuggestion Suggest(HelperPick pick,Player enemy,long? souls) {
            return new ItemSuggestion {
                Id=pick.Id,Name=pick.Name,Cost=pick.Cost,Why=pick.Why,Condition=pick.Condition,
                Priority=pick.Score,Target=Hero(enemy),Image=pick.Image,Alternative=pick.Tier>0,Coverage=1,
                Affordable=souls.HasValue&&pick.Cost.HasValue?(bool?)(pick.Cost<=souls):null
            };
        }

        static string Hero(Player player) { return string.IsNullOrEmpty(player.HeroName)?LocalSnapshot.HeroName(player.Hero):player.HeroName; }

        internal static ItemSuggestion[] Pick(IEnumerable<ItemSuggestion> items) {
            var candidates = Merge(items).ToArray();
            var now = candidates.FirstOrDefault(p=>p.Affordable==true&&!p.Alternative);
            var later = candidates.FirstOrDefault(p=>p.Affordable==false&&!p.Alternative);
            var observed = candidates.FirstOrDefault(p=>p.EvidenceBacked&&p!=now&&p!=later);
            var featured = new[]{now,later,observed}.Where(p=>p!=null).Concat(candidates).Distinct();
            return featured.Take(4).Concat(candidates).Distinct().ToArray();
        }

        internal static IEnumerable<ItemSuggestion> Merge(IEnumerable<ItemSuggestion> items) {
            return items.GroupBy(p=>p.Id).Select(group=>{
                var best=group.OrderByDescending(p=>p.EvidenceBacked).ThenBy(p=>p.Alternative).ThenByDescending(p=>p.Priority).First();
                var targets=group.Select(p=>p.Target).Where(t=>!string.IsNullOrEmpty(t)).Distinct().ToArray();
                return new ItemSuggestion {
                    Id=best.Id,Name=best.Name,Cost=best.Cost,Why=best.Why,Condition=best.Condition,Image=best.Image,
                    Affordable=best.Affordable,Priority=best.Priority,Alternative=group.All(p=>p.Alternative),
                    EvidenceBacked=group.Any(p=>p.EvidenceBacked),Coverage=targets.Length,Target=string.Join(", ",targets)
                };
            }).OrderBy(p=>p.Alternative).ThenByDescending(p=>p.EvidenceBacked).ThenByDescending(p=>p.Coverage)
                .ThenByDescending(p=>p.Priority).ThenBy(p=>p.Cost??int.MaxValue).ThenBy(p=>p.Id);
        }
    }
}
