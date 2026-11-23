"use strict";

(() => {
  const bridge = window.chrome?.webview;
  if (!bridge) return;
  const sections = ["overview", "heroes", "playstyle", "matchups", "laning", "history"];
  const captions = {
    overview:["Overview","Обзор"], heroes:["Heroes","Герои"], playstyle:["Playstyle","Стиль игры"],
    matchups:["Matchups","Матчапы"], laning:["Laning","Лайнинг"], history:["Match history","История матчей"]
  };
  const regions = Object.fromEntries(["scene","toolbar","identity","tabs","scope","content","source"].map(id => [id, document.getElementById(id)]));
  const keys = new Map();
  let state, trend = "kda", sort = "matches";
  function pick(english, russian) { return state.language === "ru" ? russian : english; }
  function node(tag, className, ...children) {
    const element = document.createElement(tag);
    if (className) element.className = className;
    for (const child of children) if (child != null) element.append(child instanceof Node ? child : String(child));
    return element;
  }
  function update(key, values, render) {
    const signature = JSON.stringify(values);
    if (keys.get(key) === signature) return;
    regions[key].replaceChildren(render());
    keys.set(key, signature);
  }
  function send(action, data = {}) { bridge.postMessage({ action, generation:state.generation, ...data }); }
  function scope(data) { send("scope", { tab:state.tab, hero:state.hero, mode:state.mode, limit:state.limit, ...data }); }
  function button(text, action, className = "") {
    const control = node("button", className, text); control.type = "button";
    control.addEventListener("click", action); return control;
  }
  function image(id, className, alt = "") {
    const img = node("img", className); img.alt = alt; img.decoding = "async";
    img.src = "media/" + id + ".png?v=" + state.generation + "." + state.assets;
    img.addEventListener("error", () => img.remove(), { once:true });
    return img;
  }
  function number(value, digits = 1) {
    return Number.isFinite(value) ? new Intl.NumberFormat(state.language, {maximumFractionDigits:digits}).format(value) : missing();
  }
  function missing() { return pick("No data","Нет данных"); }
  function mode(value) { return value === 4 ? pick("Ranked","Рейтинг") : value === 1 ? pick("Unranked","Обычный") : pick("All modes","Все режимы"); }
  function time(value) { return Math.floor(value / 60) + ":" + String(value % 60).padStart(2,"0"); }
  function result(value, compact = false) {
    if (value == null) return compact ? "·" : missing();
    return value ? (compact ? pick("W","В") : pick("Win","Победа")) : (compact ? pick("L","П") : pick("Loss","Поражение"));
  }
  function empty(text = missing()) { return node("p","small",text); }
  function picker(label, values, current, action) {
    const select = node("select"); select.setAttribute("aria-label",label);
    for (const [value, text] of values) {
      const option = node("option","",text); option.value = String(value); select.add(option);
    }
    select.value = String(current);
    select.addEventListener("change", () => action(select.value));
    return select;
  }
  function panel(title, ...content) { return node("section","panel",node("h3","",title), ...content); }
  function cards(values, max = values.length) {
    const grid = node("div","grid",...values.slice(0,max).map(item => {
      const metric = node("article","panel metric",node("span","small",item.label),node("strong","",item.formatted),node("small","","n=" + item.n));
      metric.dataset.key = item.key; return metric;
    }));
    grid.dataset.count = Math.min(max,values.length);
    return grid;
  }
  function identity() {
    const avatar = node("div","avatar-wrap",node("span","",state.name.slice(0,1).toUpperCase()));
    if (state.avatar) {
      const photo = image("avatar","","");
      photo.addEventListener("load", () => avatar.replaceChildren(photo), { once:true });
      avatar.append(photo);
    }
    const heading = node("h1","",state.name); heading.id = "player-name";
    const badges = state.tags.slice(0,4).map(tag => { const item = node("span","badge",tag.label); item.title = tag.reason; return item; });
    if (state.likelyParty) {
      const item = node("span","badge",pick("Party evidence","Сведения о пати")); item.title = state.likelyParty; badges.push(item);
    }
    const highlights = ["win","ranked","kda"].map(key => state.profileMetrics.find(item => item.key === key)).filter(Boolean)
      .map(item => node("div","",node("span","small",item.label + " · n=" + item.n),node("strong","",item.formatted)));
    const left = node("div","hero-copy",node("div","minor",avatar,node("span","badge",state.rank),...badges),
      heading,node("div","headline",...highlights,
        node("div","",node("span","small",pick("Recent games","Недавние матчи")),node("strong","",state.mainTotal))));
    const right = node("div","main-hero",node("span","eyebrow",pick("Most played","Чаще всего")),
      node("strong","",state.mainHero ? state.mainName : missing()),
      node("small","",state.mainCount + "/" + state.mainTotal + " · " + state.mainWins));
    return node("div","hero-stage",state.art && state.heroArt ? image("art","key-art") : null,left,right);
  }
  function coverage() {
    if (state.status === "cooldown") return pick("Public source busy","Публичный источник занят");
    return (state.loading ? pick("Syncing · ","Загружаем · ") : "") +
      state.coverage + "/" + state.scope + pick(" with final stats"," с итоговой статистикой");
  }
  function recentResults() {
    return state.matches.length ? node("div","result-strip", ...state.matches.map(match => {
      const cell = node("span",match.won === true ? "win" : match.won === false ? "loss" : "",result(match.won,true));
      cell.title = match.name + " · " + result(match.won) + " · " + match.date;return cell;
    })) : empty(pick("No completed games in this scope.","В этой выборке нет завершённых матчей."));
  }
  function form() {
    if (!state.form.length) return panel(pick("Recent form","Текущая форма"),
      empty(pick("20 games are needed for a 10 vs 10 comparison.","Для сравнения 10 с 10 нужно 20 матчей.")));
    const labels = node("div","comp",node("small","",""),node("small","",pick("Latest 10","Последние 10")),node("small","",pick("Previous 10","Предыдущие 10")));
    return panel(pick("Recent form","Текущая форма"),labels,...["win","kda","damage","economy"].map(key => {
      const a = state.form[0].find(value => value.key === key), b = state.form[1].find(value => value.key === key);
      return node("div","comp",node("span","small",a.label),
        node("span","",a.formatted,node("small",""," · n=" + a.n)),node("span","",b.formatted,node("small",""," · n=" + b.n)));
    }));
  }
  function distribution() {
    const maximum = Math.max(1,...state.distribution.map(hero => hero.n));
    return panel(pick("Hero distribution","Распределение матчей по героям"),...state.distribution.map(hero => {
      const gauge = node("progress"); gauge.max = maximum; gauge.value = hero.n; gauge.setAttribute("aria-label",hero.name);
      return node("div","row",node("div","cell",image(hero.id,"portrait"),node("span","cut",hero.name)),node("div","hero-bars",gauge),node("strong","",hero.n));
    }),state.distribution.length ? empty(pick("Last 30 public games","До 30 последних публичных матчей")) : empty());
  }
  function overview() {
    return node("div","",cards(state.metrics,8),node("div","split",
      panel(pick("Results · newest first","Результаты · новые слева"),recentResults(),
        node("p","small",state.play?.description || missing())),form()),distribution());
  }
  function trendPanel() {
    const options = {kda:["KDA ratio","KDA"],damage:["Hero damage","Урон героям"],objectives:["Objectives","Строения"],
      healing:["Healing","Лечение"],souls:["Souls","Души"],deaths:["Deaths","Смерти"]};
    const label = pick(...options[trend]);
    const points = (state.trend || []).map((match,index) => ({x:index + 1,y:match[trend],hint:match.date + " · " + result(match.result)}));
    const metric = picker(pick("Trend metric","Показатель графика"),Object.entries(options).map(([id,strings]) => [id,pick(...strings)]),trend,value => {
      trend = value; renderContent(); document.getElementById("trend-metric")?.focus();
    }); metric.id = "trend-metric";
    const chart = profileChart(points,{label,unit:label,language:state.language,axis:pick("Match number · oldest first","Номер матча · старые слева"),formatX:String});
    return panel(pick("Performance trend","Динамика показателей"),node("div","spread",metric,
      node("small","","n=" + points.filter(point => Number.isFinite(point.y)).length + "/" + points.length)),chart || empty());
  }
  function economy() {
    const choice = state.economyMatch?.id || "";
    const select = picker(pick("Economy match","Матч для графика"),[["",pick("Choose match","Выберите матч")],...state.matches.map(m => [m.id,m.date+" · #"+m.id])],
      choice,id => id && send("match",{match:id}));
    const points = (state.economy || []).map(point => ({...point,hint:time(point.x)}));
    const label = pick("Souls over game time","Души по ходу матча");
    return panel(label,select,profileChart(points,{label,unit:pick("souls","душ"),language:state.language,
      axis:pick("Match clock","Время матча"),formatX:time}) || empty());
  }
  function table(headings, rows) {
    return node("div","table-wrap",node("table","",node("thead","",node("tr","",...headings.map(label => node("th","",label)))),
      node("tbody","",...rows.map(row => node("tr","",...row.map(cell => node("td","",cell)))))));
  }
  function heroRows() {
    const options = [["matches",pick("Most games","Больше матчей")],["win",pick("Win rate","Винрейт")],
      ["kda","KDA"],["damage",pick("Damage per minute","Урон в минуту")],["date",pick("Most recent","Последняя игра")]];
    const values = [...(state.heroRows || [])];
    const key = row => sort === "matches" ? row.matches : sort === "date" ? row.lastUnix :
      sort === "win" && row.metrics.win.n < 5 ? -1 : row.metrics[sort]?.value ?? -1;
    values.sort((a,b) => key(b) - key(a) || b.matches - a.matches || a.id - b.id);
    const metricKeys = ["win","kda","damage","objectives","economy","healing","duration"];
    const labels = Object.fromEntries(state.metrics.map(m => [m.key,m.label]));
    const control = picker(pick("Sort heroes","Сортировка героев"),options,sort,value => { sort=value; renderContent(); document.getElementById("hero-sort")?.focus(); });
    control.id = "hero-sort";
    return panel(pick("Hero roster","Герои игрока"),control,
      table([pick("Hero","Герой"),pick("Wins · Games","Победы · Игры"),"K / D / A",...metricKeys.map(key => labels[key]),pick("Last played","Последняя игра"),pick("Mode","Режим")],
        values.map(hero => [
          button("",() => scope({hero:hero.id}),"hero-link"),
          hero.wins + " / " + hero.matches,[hero.kills,hero.deaths,hero.assists].join(" / "),
          ...metricKeys.map(key => {
            const m = hero.metrics[key];const text = node("abbr","",m.formatted);text.title="n=" + m.n;return text;
          }),hero.last,hero.modes.map(mode).join(" / ")
        ].map((cell,index) => { if (index === 0) cell.append(image(hero.id,"portrait"),node("span","",hero.name));return cell; }))));
  }
  function heroes() {
    return node("div","",cards(state.metrics),node("div","split",trendPanel(),form()),
      node("div","split",economy(),panel(pick("Damage split · averaged rates","Структура урона · средние за минуту"),
        cards(state.metrics.filter(metric => ["damage","objectives"].includes(metric.key))),
        empty(pick("Each track shows its own coverage. Missing damage is omitted.","У каждой категории свой охват. Пропущенный урон не учитывается.")))),
      panel(pick("Win/loss history","Победы и поражения"),recentResults()),heroRows());
  }
  function playstyle() {
    if (!state.play) return empty();
    const summary = state.play;
    const rows = summary.metrics.map(metric => {
      let range = null;
      if (Number.isFinite(metric.Low) && Number.isFinite(metric.High) && metric.High > metric.Low) {
        range = node("meter");range.min=metric.Low;range.max=metric.High;range.value=metric.Value;
        range.setAttribute("aria-label",metric.Label+" · "+pick("observed range","наблюдаемый диапазон"));
        range.title=number(metric.Low)+"–"+number(metric.High)+" "+metric.Unit;
      }
      return node("div","row",node("div","cut",node("span","",metric.Label),node("div","small",metric.Unit+" · n="+metric.Count)),
        range,node("strong","",number(metric.Value)));
    });
    return node("div","",panel(pick("How this player approaches a match","Как игрок проводит матч"),node("p","",summary.description),
      node("small","","n=" + summary.matches + " · " + mode(state.mode))),
      node("div","split",panel(pick("Measured performance","Показатели в выборке"),...rows),
        panel(pick("Recurring contributions","Повторяющийся вклад"),
          ...(summary.contributions.length ? summary.contributions.map(line => node("p","",line)) : [empty()]),
          empty(pick("A peer baseline for hero, skill bracket, mode and patch is unavailable.","Нет базы для сравнения по герою, рангу, режиму и патчу.")))),
      ...(state.form.length ? [form()] : []),
      panel(pick("Tactical notes","Тактические заметки"),node("p","",summary.tactics)));
  }
  function matchupRow(enemy, global) {
    const quality = enemy.evidence === 0 ? pick("Insufficient","Мало данных") : enemy.evidence === 1 ? pick("Preliminary","Предварительно") : pick("10+ scored","10+ с результатом");
    const strength = global || enemy.evidence < 2 || enemy.rate === 50 ? "" : enemy.rate > 50 ? "rate-win" : "rate-loss";
    return node("div","row matchup",node("div","cell",image(enemy.id,"portrait"),node("div","cut",node("strong","",enemy.name),node("div","small",enemy.last))),
      node("div","",node("strong",strength,number(enemy.rate)+"%"),node("div","small",enemy.wins+"–"+enemy.losses+" · n="+enemy.n)),
      node("span","evidence",global ? pick("All public players","Публичная выборка") : quality));
  }
  function matchups() {
    const credible = state.personal.filter(enemy => enemy.evidence === 2).sort((a,b) => b.rate-a.rate || b.n-a.n);
    const minor = state.personal.filter(enemy => enemy.evidence < 2);
    const list = (values,global=false) => values.length ? values.map(enemy => matchupRow(enemy,global)) : [empty()];
    const fetch = button(pick("Load global matchup","Загрузить общие матчапы"),() => send("global"));
    fetch.disabled = !state.mode || state.globalLoading || !state.network;
    const caption = !state.mode ? pick("Select Ranked or Unranked to load a comparable public sample.","Выберите рейтинг или обычный режим для публичной выборки.") :
      state.globalLoading ? pick("Loading public sample…","Загружаем публичную выборку…") :
      (state.globalDate || (state.globalAttempted ? pick("Public source unavailable","Публичный источник недоступен") : ""));
    return node("div","",panel(pick("Personal matchups · opposing team","Личные матчапы · команда противника"),
      empty(pick("Each enemy hero is counted once per verified match. Ranking starts at 10 scored meetings.","Каждый вражеский герой считается один раз за подтверждённый матч. Ранжирование с 10 встреч."))),
      node("div","split",panel(pick("Best results against","Лучшие результаты против"),...list(credible.slice(0,6))),
        panel(pick("Worst results against","Худшие результаты против"),...list(credible.slice(-6).reverse()))),
      ...(minor.length ? [panel(pick("Smaller samples","Малые выборки"),...list(minor))] : []),
      panel(pick("Global team matchup · last 30 days","Общие командные матчапы · последние 30 дней"),
        node("div","spread",fetch,node("small","",caption)),
        empty(pick("Deadlock API · normal games · selected mode · n ≥ 100 · patches may overlap.","Deadlock API · обычный формат · выбранный режим · n ≥ 100 · возможны разные патчи.")),
        ...list((state.global || []).slice(0,30),true)));
  }
  function laning() {
    const selector = picker(pick("Early game match","Матч для ранней статистики"),[["",pick("Choose match","Выберите матч")],
      ...state.matches.map(m => [m.id,m.date+" · #"+m.id])],state.earlyMatch?.id || "",id => id&&send("match",{match:id}));
    const samples = state.early || [];
    const label = pick("Recorded souls from 0:00 to 10:00","Души в записях с 0:00 по 10:00");
    const points = samples.map(sample => ({x:sample.Second,y:sample.Souls,hint:time(sample.Second)}));
    const exact = [0,300,600].map(second => {
      const point = samples.find(s => s.Second === second);
      return node("div","panel metric",node("span","small",pick("Souls at ","Души в ")+time(second)),
        node("strong","",number(point?.Souls)),node("small","",pick("Exact checkpoint","Точная отметка")));
    });
    return node("div","",panel(pick("Opening timeline","Хронология начала матча"),selector,
      node("p","small",pick("Recorded checkpoints only. Lane opponents and lane swaps are unavailable.","Только записанные точки. Соперники и смены линий недоступны.")),
      profileChart(points,{label,unit:pick("souls","душ"),language:state.language,axis:pick("Match clock · 0–10 min","Время матча · 0–10 мин"),formatX:time,maxX:600}) || empty()),
      node("div","grid section-gap",...exact),
      panel(pick("Recorded checkpoints","Записанные точки"),
        table([pick("Time","Время"),pick("Souls","Души"),pick("Last hits","Добивания"),pick("Denies","Денаи"),"K / D",pick("All hero damage","Весь урон героям")],
          samples.map(s => [time(s.Second),number(s.Souls),number(s.LastHits),number(s.Denies),number(s.Kills)+" / "+number(s.Deaths),number(s.Damage)]))));
  }
  function history() {
    const selected = state.selectedMatch;
    const header = selected ? panel(selected.name+" · "+result(selected.won)+" · #"+selected.id, node("p","",selected.date+" · "+selected.duration),
      cards(state.selectedMetrics || []),state.canReview?button(pick("Open Match Review","Открыть разбор"),() => send("review",{match:selected.id})):null) : null;
    return node("div","",header,panel(pick("Completed matches","Завершённые матчи"),...state.matches.map(m=>node("div","row",
      node("div","cell",image(m.hero,"portrait"),node("div","cut",node("strong","",m.name),node("div","small",m.date+" · "+mode(m.mode)+" · "+m.duration))),
      node("small",m.won===true?"state-win":m.won===false?"state-loss":"",result(m.won)+" · "+number(m.kills,0)+" / "+number(m.deaths,0)+" / "+number(m.assists,0)),
      button(pick("Details","Детали"),() => send("match",{match:m.id})))),
      state.matches.length ? null : empty()));
  }
  function renderContent() {
    const shared = [state.language,state.generation,state.tab,state.hero,state.mode,state.limit,state.assets,state.scope,state.matches,state.metrics];
    const inputs = {overview:[state.distribution,state.form,state.play],heroes:[state.heroRows,state.form,state.trend,state.economy,state.economyMatch,trend,sort],
      playstyle:[state.play,state.form],matchups:[state.personal,state.global,state.globalLoading,state.globalAttempted,state.globalDate,state.network],
      laning:[state.early,state.earlyMatch],history:[state.selectedMatch,state.selectedMetrics,state.canReview]};
    update("content",[...shared,...inputs[state.tab]],() => ({overview,heroes,playstyle,matchups,laning,history})[state.tab]());
  }
  bridge.addEventListener("message", event => {
    const next = event.data;
    if (!next || !sections.includes(next.tab) || state && next.generation < state.generation) return;
    const changed = !state || state.generation !== next.generation || state.tab !== next.tab;
    if (!state || state.generation !== next.generation) {sort="matches";trend="kda";}
    state = next;
    if (changed) window.scrollTo(0,0);
    document.documentElement.lang = state.language;
    document.body.classList.toggle("motion",state.motion);
    document.documentElement.style.setProperty("--shade",String(state.darkness/100));
    document.documentElement.style.setProperty("--blur",state.blur+"px");
    document.documentElement.style.setProperty("--plate",String(state.opacity/100));
    document.documentElement.style.setProperty("--zoom",String(state.scale/100));
    update("scene",[state.art,state.scene,state.assets],() => state.art && state.scene !== 2 ? image("city","") : document.createDocumentFragment());
    update("toolbar",[state.language,state.generation,state.notesAvailable,state.note],() => {
      const box = node("div","minor",button(pick("‹ Back","‹ Назад"),() => send("back"),"ghost"),
        node("span","caption",pick("Player dossier","Профиль игрока")));
      const right = node("div","minor",state.notesAvailable?button(state.note?pick("Edit note","Редактировать заметку"):pick("Add note","Добавить заметку"),() => send("note"),"ghost"):null,
        button(pick("Native view","Нативный вид"),() => send("native"),"ghost"));
      return node("div","spread",box,right);
    });
    update("identity",[state.language,state.generation,state.name,state.rank,state.avatar,state.assets,state.focusHero,state.heroArt,state.mainName,state.mainCount,state.mainTotal,state.mainWins,state.profileMetrics,state.tags,state.likelyParty,state.art],identity);
    const tabFocused = regions.tabs.contains(document.activeElement);
    update("tabs",[state.language,state.tab],() => {
      const list = document.createDocumentFragment();
      for (const key of sections) {const item = button(pick(...captions[key]),() => scope({tab:key}));if (state.tab === key) item.setAttribute("aria-current","page");list.append(item);}
      return list;
    });
    if (tabFocused && !regions.tabs.contains(document.activeElement)) regions.tabs.querySelector('[aria-current="page"]')?.focus();
    const scopeKey=[state.language,state.tab,state.hero,state.mode,state.limit,state.heroes];
    update("scope",scopeKey,() => node("div","spread",node("div","filters",
      picker(pick("Hero","Герой"),[[0,["heroes","matchups","laning"].includes(state.tab)?pick("Most played","Чаще всего"):pick("All heroes","Все герои")],
        ...state.heroes.map(hero => [hero.id,hero.name])],state.hero,value => scope({hero:Number(value)})),
      picker(pick("Mode","Режим"),[0,4,1].map(value => [value,mode(value)]),state.mode,value => scope({mode:Number(value)})),
      picker(pick("Sample","Выборка"),[10,20,30].map(value => [value,value + pick(" games"," матчей")]),state.limit,value => scope({limit:Number(value)}))),
      node("output","small")));
    regions.scope.querySelector("output").textContent=coverage();
    renderContent();
    update("source",[state.language,state.updated],() => node("p","",
      pick("Source: Deadlock API public match history and metadata. Statistics describe the selected sample. ","Источник: публичная история и метаданные Deadlock API. Показатели относятся к выбранной выборке. ") +
      (state.updated ? pick("History updated ","История обновлена ")+state.updated : "")));
  });
  bridge.postMessage({action:"ready"});
})();
