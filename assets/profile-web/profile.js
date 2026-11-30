"use strict";

(() => {
  const bridge = window.chrome?.webview;
  if (!bridge) return;
  const sections = ["overview", "heroes", "playstyle", "history", "matchups", "laning"];
  const captions = {
    overview:["Overview","Обзор"], heroes:["Heroes","Герои"], playstyle:["Playstyle","Стиль игры"],
    matchups:["Opponents","Противники"], laning:["Laning","Лайнинг"], history:["Matches","Матчи"]
  };
  const regions = Object.fromEntries(["scene","toolbar","identity","tabs","scope","content","source"].map(id => [id, document.getElementById(id)]));
  const keys = new Map();
  let state, trend = "kda", sort = "matches", matchupSort = "meetings", matchupMin = 5;
  const renderNotes=createProfileNotes({node,button,pick,send,image,games});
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
  function iconButton(kind,label,activate) {
    const paths={back:"M14 5 7 12l7 7",note:"M6 3h9l4 4v14H6z M9 11h7m-7 4h7",window:"M4 5h16v14H4z M4 9h16"};
    const svg=document.createElementNS("http://www.w3.org/2000/svg","svg");
    const path=document.createElementNS(svg.namespaceURI,"path");
    svg.setAttribute("viewBox","0 0 24 24");svg.setAttribute("aria-hidden","true");
    path.setAttribute("d",paths[kind]);svg.append(path);
    const control=button(label,activate,"ghost icon-button");
    control.prepend(svg);return control;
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
  function period(value) {
    return value === 4 ? pick("Ranked · current season","Рейтинг · текущий сезон") :
      value === 5 ? pick("Ranked · previous season","Рейтинг · прошлый сезон") :
      value === 1 ? pick("Unranked","Обычные игры") : pick("All games","Все игры");
  }
  function games(value) {
    if (state.language !== "ru") return value + (value === 1 ? " match" : " matches");
    const kind = new Intl.PluralRules("ru").select(value);
    return value + " " + ({one:"матч",few:"матча",many:"матчей"}[kind] || "матча");
  }
  function percent(value) { return Number.isFinite(value) ? number(value) + "%" : missing(); }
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
      const metric = node("article","panel metric",node("span","small",item.label),node("strong","",item.formatted),node("small","",item.n ? games(item.n) : ""));
      metric.dataset.key = item.key; return metric;
    }));
    grid.dataset.count = Math.min(max,values.length);
    return grid;
  }
  function field(label) {
    const input=node("input","field search-field");
    input.type="search";input.placeholder=label;input.setAttribute("aria-label",label);
    return input;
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
      .map(item => {
        const value = node("div","",node("span","small",item.label),node("strong","",item.formatted));
        if (item.n) value.title = games(item.n);
        return value;
      });
    const left = node("div","hero-copy",node("div","minor",avatar,node("span","badge",state.rank),...badges),
      heading,node("div","headline",...highlights,
        node("div","",node("span","small",pick("Available matches","Доступные матчи")),node("strong","",state.mainTotal))));
    const right = node("div","main-hero",node("span","eyebrow",state.mainConfirmed ? pick("Main hero","Основной герой") : pick("Most played","Чаще всего")),
      node("div","main-name",state.mainHero?image(state.mainHero,"portrait"):null,node("strong","",state.mainHero ? state.mainName : missing())),
      state.mainHero ? node("small","",games(state.mainCount)+" · "+percent(state.mainWins)+" · "+pick("available history","по доступной истории")) : null,
      state.seasonHero ? node("small","",state.seasonHeroPeriod+": "+state.seasonHeroName+" · "+games(state.seasonGames)+(state.seasonTies>1?pick(" · tied"," · поровну"):"")) : null,
      state.recentHero ? node("small","",pick("Last ","Последние ")+state.heroHeaderGames+": "+state.recentHeroName+" · "+games(state.recentGames)+(state.recentTies>1?pick(" · tied"," · поровну"):"")) : null);
    return node("div","hero-stage",state.art && state.heroArt ? image("art","key-art") : null,left,right);
  }
  function coverage() {
    if (!state.network&&state.scope) return state.updated ?
      pick("Saved data · ","Сохранённые данные · ")+state.updated:pick("Saved data","Сохранённые данные");
    if (!state.seasonKnown) return pick("Season dates unavailable","Даты сезона недоступны");
    if (state.tab === "matchups") {
      if (state.loading) return pick("Checked ","Проверено ")+state.processed+pick(" of "," из ")+games(state.scope);
      const progress = pick("Verified lineups: ","Подтверждены составы: ")+games(state.verified)+pick(" of "," из ")+state.scope;
      return state.status === "cooldown" ? progress+" · "+pick("Source limit reached","Лимит источника") : progress;
    }
    if (state.status === "cooldown") return pick("Public source busy","Публичный источник занят");
    if (state.status === "error") return pick("Public statistics unavailable","Публичная статистика недоступна");
    if (state.loading) return pick("Loading match details…","Загружаем детали матчей…");
    return state.coverage ? pick("Analyzed: ","Проанализировано: ")+games(state.coverage) : "";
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
        node("span","",a.formatted,a.n?node("small",""," · "+games(a.n)):null),node("span","",b.formatted,b.n?node("small",""," · "+games(b.n)):null));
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
    if (state.tab === "playstyle") {
      for (const key of ["damage","objectives","healing","souls"]) options[key]=[options[key][0]+"/min",options[key][1]+"/мин"];
      options.result = [pick("Result · 1 win, 0 loss","Результат · 1 победа, 0 поражение"),pick("Result · 1 win, 0 loss","Результат · 1 победа, 0 поражение")];
    }
    if (!options[trend]) trend = "kda";
    const label = pick(...options[trend]);
    const points = (state.trend || []).map((match,index) => ({x:index+1,y:trend==="result"?(match.result==null?null:Number(match.result)):match[trend],hint:[match.date,match.name,result(match.result)].filter(Boolean).join(" · "),outcome:match.result,match:match.id}));
    const metric = picker(pick("Trend metric","Показатель графика"),Object.entries(options).map(([id,strings]) => [id,pick(...strings)]),trend,value => {
      trend = value; renderContent(); document.getElementById("trend-metric")?.focus();
    }); metric.id = "trend-metric";
    const chart = profileChart(points,{label,unit:label,language:state.language,axis:pick("Match number · oldest first","Номер матча · старые слева"),formatX:String,open:state.canReview?id=>send("review",{match:id}):null});
    return panel(pick("Performance trend","Динамика показателей"),node("div","spread",metric,
      node("small","",games(points.filter(point => Number.isFinite(point.y)).length))),chart || empty());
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
            const m = hero.metrics[key];const text = node("abbr","",m.formatted);text.title=games(m.n);return text;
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
      return node("article","style-stat",
        node("div","spread",node("span","",metric.Label),node("strong","",number(metric.Value))),
        range,node("small","",metric.Unit+(metric.Count?" · "+games(metric.Count):"")),
        range?node("small","range-label",number(metric.Low)+"–"+number(metric.High)):null);
    });
    const events=(title,values)=>values.length?panel(title,...values.map(row=>node("div","row",
      node("div","cell",image(row.id,"portrait"),node("span","",row.name)),node("strong","",row.count),node("small","",percent(row.percent))))):null;
    const won=state.matches.filter(m=>m.won===true).length, lost=state.matches.filter(m=>m.won===false).length;
    const resultChart=node("progress");resultChart.max=Math.max(1,won+lost);resultChart.value=won;
    resultChart.setAttribute("aria-label",pick("Wins as a share of scored matches","Доля побед среди матчей с результатом"));
    const favorite=state.items.length?panel(pick("Most frequently bought","Чаще всего покупает"),
      node("div","purchase-grid",...state.items.map(row=>node("article","purchase-card",
        row.icon?image("item-"+row.id,"portrait"):null,node("div","",node("strong","",row.name),
        node("div","small",percent(row.games*100/row.total)+" · "+games(row.games)+" · "+time(row.time)))))),
      empty(pick("Share of matches with purchase records · average first purchase · item versions may vary",
        "Доля среди матчей с покупками · среднее время первой покупки · версии предметов могли меняться"))):null;
    return node("div","",panel(pick("Player style","Игровой стиль"),node("p","",summary.description),node("div","style-grid",...rows)),
      node("div","split",trendPanel(),panel(pick("Results in this period","Результаты за период"),
        node("p","",pick("Wins: ","Победы: ")+won+" · "+pick("Losses: ","Поражения: ")+lost),resultChart,recentResults())),
      ...(state.form.length ? [form()] : []),favorite,
      node("div","split",events(pick("Most kills against","Чаще всего убивает"),state.kills),events(pick("Most deaths to","Чаще всего погибает от"),state.deaths)));
  }
  let matchupQuery="";
  function matchupRow(enemy, global) {
    const quality = enemy.evidence === 0 ? pick("Insufficient","Мало данных") : enemy.evidence === 1 ? pick("Preliminary","Предварительно") : pick("10+ scored","10+ с результатом");
    const strength = global || enemy.evidence < 2 || enemy.rate === 50 ? "" : enemy.rate > 50 ? "rate-win" : "rate-loss";
    return node("div","row matchup",node("div","cell",image(enemy.id,"portrait"),node("div","cut",node("strong","",enemy.name),node("div","small",enemy.last))),
      node("div","",node("strong",strength,number(enemy.rate)+"%"),node("div","small",enemy.wins+"–"+enemy.losses+" · "+games(enemy.n))),
      node("span","evidence",global ? pick("Public players","Публичная выборка") : quality));
  }
  function matchups() {
    // Shrink raw rates toward 50% so an extreme result from five games weighs less than a sustained record.
    const weighted = enemy => (enemy.wins+2.5)/(enemy.n+5);
    const credible = state.personal.filter(enemy=>enemy.n>=matchupMin).sort((a,b)=>weighted(b)-weighted(a)||b.n-a.n);
    const worst = credible.length>1?credible.slice(Math.max(1,credible.length-4)).reverse():[];
    const top = credible.slice(0,Math.min(4,credible.length-worst.length));
    const keys = {meetings:["Meetings","Встречи"],rate:["Win rate","Доля побед"],wins:["Wins","Победы"],
      losses:["Losses","Поражения"],lastUnix:["Last meeting","Последняя встреча"]};
    const sorted = [...state.personal].sort((a,b)=>(matchupSort==="meetings"?b.n-a.n:b[matchupSort]-a[matchupSort])||b.n-a.n||a.id-b.id);
    const selectSort = picker(pick("Sort opponents","Сортировка противников"),Object.entries(keys).map(([id,title])=>[id,pick(...title)]),
      matchupSort,value=>{matchupSort=value;renderContent();document.getElementById("matchup-sort")?.focus();});
    selectSort.id="matchup-sort";
    const minimum=picker(pick("Minimum meetings","Минимум встреч"),[5,10,15,20].map(n=>[n,pick("At least ","От ")+games(n)]),
      matchupMin,value=>{matchupMin=Number(value);renderContent();document.getElementById("matchup-min")?.focus();});
    minimum.id="matchup-min";
    const list = (values,global=false) => values.length ? values.map(enemy => matchupRow(enemy,global)) : [empty()];
    const fetch = button(pick("Load global matchup","Загрузить общие матчапы"),() => send("global"));
    fetch.disabled = !state.mode || !state.hero || !state.seasonKnown || state.globalLoading || !state.network;
    const caption = !state.mode||!state.hero ? pick("Choose a hero and a game period.","Выберите героя и период.") :
      state.globalLoading ? pick("Loading public sample…","Загружаем публичную выборку…") :
      (state.globalDate || (state.globalAttempted ? pick("Public source unavailable","Публичный источник недоступен") : ""));
    const filter=field(pick("Find opponent hero","Найти героя противника"));
    filter.value=matchupQuery;
    const opponents=node("div","opponent-list");
    function showOpponents(){
      const key=matchupQuery.trim().normalize("NFKC").toLocaleLowerCase();
      opponents.replaceChildren(...list(sorted.filter(enemy=>enemy.name.normalize("NFKC").toLocaleLowerCase().includes(key))));
    }
    filter.addEventListener("input",()=>{matchupQuery=filter.value;showOpponents();});
    showOpponents();
    return node("div","",panel(pick("Personal matchups · opposing team","Личные матчапы · команда противника"),
      node("div","spread",empty(pick("One meeting per enemy hero in a match with verified teams.","Одна встреча с героем за матч с подтверждёнными командами.")),minimum)),
      node("div","split",panel(pick("Best results against","Лучшие результаты против"),...list(top)),
        panel(pick("Worst results against","Худшие результаты против"),...list(worst))),
      panel(pick("All matchups","Все противостояния"),node("div","filters",filter,selectSort),opponents),
      panel(pick("Global team matchup","Общие командные матчапы"),
        node("div","spread",fetch,node("small","",caption)),
        empty(state.season||pick("Unranked · last 30 days","Обычные · последние 30 дней")),
        ...list((state.global || []).slice(0,30),true)));
  }
  function laning() {
    const label=pick("Mean souls by minute","Средние души по минутам");
    const windowControl=node("div","segmented",...[50,10].map(n=>{
      const control=button(pick("Last ","Последние ")+games(n),()=>send("lane",{limit:n}));
      control.setAttribute("aria-pressed",String(state.laneLimit===n));
      return control;
    }));
    const pages=(state.lanes||[]).map(group=>{
      const points=group.Points.map(point=>({x:point.Second,y:point.Metrics[0].Value,hint:time(point.Second)+" · "+games(point.Metrics[0].Count)}));
      const distribution=group.Distribution.map((value,index)=>({x:index+1,y:value,hint:pick("Sorted result ","Результат по возрастанию ")+(index+1)}));
      return node("div","section-gap",
        panel(mode(group.Mode)+" · "+games(group.Games),
          empty(pick("Early checkpoints available in ","Есть замеры начала игры: ")+games(group.Recorded)),
          profileChart(points,{label,unit:pick("souls","душ"),language:state.language,axis:pick("Match clock · 0–10 min","Время матча · 0–10 мин"),formatX:time,maxX:600,xTicks:[0,180,300,360,540,600],tone:group.Mode===4?"gold":"blue"})||empty(),
          table([pick("Minute","Минута"),pick("Souls","Души"),pick("Last hits","Добивания"),pick("Denies","Денаи"),pick("Hero damage","Урон героям"),"K / D / A"],
            group.Points.map(p=>[time(p.Second),...p.Metrics.slice(0,4).map(m=>node("span","",number(m.Value),m.Count?node("small",""," · "+games(m.Count)):null)),
              p.Metrics.slice(4).map(m=>number(m.Value)).join(" / ")]))),
        distribution.length?panel(pick("Soul distribution at 10:00","Распределение душ в 10:00"),
          profileChart(distribution,{label,unit:pick("souls","душ"),language:state.language,axis:pick("Matches, sorted by souls","Матчи по возрастанию душ"),formatX:String})):null);
    });
    return node("div","",panel(pick("Laning overview","Игра на линии"),node("div","spread",
      empty(pick("Recorded checkpoints only. Actual lane opponents are unavailable.","Точные отметки из матчей. Фактические соперники по линии неизвестны.")),windowControl)),
      ...pages,pages.length?null:panel(pick("Early match data","Данные начала матча"),empty()));
  }
  function history() {
    const selected = state.selectedMatch;
    const actions = match => node("div","history-actions",
      state.canReview?button(pick("Match Review","Разбор матча"),()=>send("review",{match:match.id})):null,
      state.canReplay?button(pick("2D Replay","2D-повтор"),()=>send("replay",{match:match.id})):null,
      !state.canReview?button(pick("Details","Детали"),()=>send("match",{match:match.id})):null);
    const header = selected ? panel(selected.name+" · "+result(selected.won)+" · #"+selected.id, node("p","",selected.date+" · "+selected.duration),
      cards(state.selectedMetrics || []),actions(selected)) : null;
    return node("div","",header,panel(pick("Completed matches","Завершённые матчи"),...state.matches.map(m=>node("div","row",
      node("div","cell",image(m.hero,"portrait"),node("div","cut",node("strong","",m.name),node("div","small",[m.date,mode(m.mode),m.duration,m.rank].filter(Boolean).join(" · ")))),
      node("div","history-score",node("small",m.won===true?"badge state-win":m.won===false?"badge state-loss":"badge",result(m.won)),
        node("strong","",number(m.kills,0)+" / "+number(m.deaths,0)+" / "+number(m.assists,0)),
        Number.isFinite(m.souls)?node("small","soul-value",number(m.souls)+" "+pick("souls","душ")):null),
      actions(m))),
      state.matches.length ? null : empty(),
      state.moreHistory?button(pick("Show older matches","Показать более старые матчи"),()=>send("more"),"more-matches"):null));
  }
  function unavailable() {
    const loading=state.loading;
    const limited=state.status==="cooldown"||state.status==="error";
    const title=loading?pick("Loading player history","Загружаем историю игрока"):limited?
      pick("Public statistics unavailable","Публичная статистика недоступна"):pick("No matches in this view","В этой выборке пока нет матчей");
    const message=loading?pick("The profile stays available while match data loads.","Профиль доступен, пока загружаются данные матчей."):limited?
      pick("Try again to refresh this profile.","Повторите запрос, чтобы обновить профиль."):
      pick("Choose another hero or period to see more matches.","Выберите другого героя или период.");
    const placeholder=loading?node("div","skeleton-grid",...Array.from({length:4},()=>node("div","skeleton",node("span"),node("span")))):null;
    if(placeholder)placeholder.setAttribute("aria-hidden","true");
    const symbol=node("span","state-symbol",loading?"◷":limited?"!":"◇");symbol.setAttribute("aria-hidden","true");
    return node("section","panel empty-state",node("div","state-line",symbol,node("div","",node("h3","",title),empty(message))),
      placeholder,limited?button(pick("Retry","Повторить"),()=>send("retryDetails"),"quiet"):
      !loading&&(state.hero||state.mode)?button(pick("All heroes and modes","Все герои и режимы"),()=>scope({hero:0,mode:0}),"quiet"):null);
  }
  function renderContent() {
    const shared = [state.language,state.generation,state.tab,state.hero,state.mode,state.limit,state.assets,state.scope,state.matches,state.metrics];
    const inputs = {overview:[state.distribution,state.form,state.play],heroes:[state.heroRows,state.form,state.trend,state.economy,state.economyMatch,trend,sort],
      playstyle:[state.play,state.form,state.trend,trend,state.items,state.kills,state.deaths],matchups:[state.personal,state.global,state.globalLoading,state.globalAttempted,state.globalDate,state.network,matchupSort,matchupMin],
      laning:[state.lanes,state.laneLimit],history:[state.selectedMatch,state.selectedMetrics,state.canReview,state.canReplay,state.moreHistory]};
    const canCompareGlobal=state.tab==="matchups"&&state.mode&&state.hero&&state.seasonKnown;
    const noData=!state.scope&&!state.matches.length&&!state.global?.length&&!canCompareGlobal;
    update("content",[...shared,...inputs[state.tab],noData,state.status,state.loading],() =>
      noData?unavailable():({overview,heroes,playstyle,matchups,laning,history})[state.tab]());
  }
  regions.tabs.addEventListener("keydown",event=>{
    const tabs=Array.from(regions.tabs.querySelectorAll("button"));
    const current=tabs.indexOf(document.activeElement);
    if(current<0||!["ArrowLeft","ArrowRight","Home","End"].includes(event.key))return;
    event.preventDefault();
    const next=event.key==="Home"?0:event.key==="End"?tabs.length-1:(current+(event.key==="ArrowLeft"?tabs.length-1:1))%tabs.length;
    tabs[next].focus();
  });
  bridge.addEventListener("message", event => {
    const next = event.data;
    if (!next || !sections.includes(next.tab) || state && next.generation < state.generation) return;
    const changed = !state || state.generation !== next.generation || state.tab !== next.tab;
    if (!state || state.generation !== next.generation) {sort="matches";trend="kda";matchupQuery="";}
    state = next;
    document.documentElement.lang = state.language;
    renderNotes(state);
    if (changed) window.scrollTo(0,0);
    document.body.classList.toggle("motion",state.motion);
    document.documentElement.style.setProperty("--shade",String(state.darkness/100));
    document.documentElement.style.setProperty("--blur",state.blur+"px");
    document.documentElement.style.setProperty("--plate",String(state.opacity/100));
    document.documentElement.style.setProperty("--zoom",String(state.scale/100));
    update("scene",[state.art,state.scene,state.assets],() => state.art && state.scene !== 2 ? image("city","") : document.createDocumentFragment());
    update("toolbar",[state.language,state.generation,state.notesAvailable,state.note],() => {
      const box = node("div","minor",iconButton("back",pick("Back","Назад"),() => send("back")),
        node("span","caption",pick("Player dossier","Профиль игрока")));
      const right = node("div","minor",state.notesAvailable?iconButton("note",state.note?pick("Edit note","Редактировать заметку"):pick("Add note","Добавить заметку"),() => send("note")):null,
        iconButton("window",pick("Desktop view","Версия для рабочего стола"),() => send("native")));
      return node("div","spread",box,right);
    });
    update("identity",[state.language,state.generation,state.name,state.rank,state.avatar,state.assets,state.heroArt,state.mainName,state.mainCount,state.mainTotal,state.mainWins,state.mainConfirmed,
      state.seasonHero,state.seasonHeroPeriod,state.seasonGames,state.seasonTies,state.recentHero,state.recentGames,state.recentTies,state.heroHeaderGames,state.profileMetrics,state.tags,state.likelyParty,state.art],identity);
    const tabFocused = regions.tabs.contains(document.activeElement);
    update("tabs",[state.language,state.tab],() => {
      const list = document.createDocumentFragment();
      for (const key of sections) {const item = button(pick(...captions[key]),() => scope({tab:key}));if (state.tab === key) item.setAttribute("aria-current","page");list.append(item);}
      return list;
    });
    if (tabFocused && !regions.tabs.contains(document.activeElement)) regions.tabs.querySelector('[aria-current="page"]')?.focus();
    const scopeKey=[state.language,state.tab,state.hero,state.mode,state.limit,state.heroes,state.season];
    const priorFocus = regions.scope.contains(document.activeElement) ? document.activeElement.getAttribute("aria-label") : null;
    update("scope",scopeKey,() => node("div","spread",node("div","filters",
      picker(pick("Hero","Герой"),[[0,["heroes","laning"].includes(state.tab)?pick("Main hero","Основной герой"):pick("All heroes","Все герои")],
        ...state.heroes.map(hero => [hero.id,hero.name])],state.hero,value => scope({hero:Number(value)})),
      picker(pick("Period","Период"),[0,4,5,1].map(value=>[value,period(value)]),state.mode,value=>scope({mode:Number(value)})),
      state.tab==="matchups"||state.tab==="laning"?null:picker(pick("Sample","Выборка"),[10,20,30,50].map(value=>[value,games(value)]),state.limit,value=>scope({limit:Number(value)}))),
      node("div","minor",node("output","small"),button(pick("Retry","Повторить"),()=>send("retryDetails"),"retry-details"))));
    if (priorFocus && !regions.scope.contains(document.activeElement)) {
      Array.from(regions.scope.querySelectorAll("select")).find(select=>select.getAttribute("aria-label")===priorFocus)?.focus();
    }
    regions.scope.querySelector("output").textContent=coverage();
    regions.scope.querySelector(".retry-details").hidden=!state.network||!["cooldown","error"].includes(state.status)||!state.scope;
    renderContent();
    update("source",[state.language,state.updated],() => node("p","",
      pick("Source: Deadlock API public match history and metadata. Statistics describe the selected sample. ","Источник: публичная история и метаданные Deadlock API. Показатели относятся к выбранной выборке. ") +
      (state.updated ? pick("History updated ","История обновлена ")+state.updated : "")));
  });
  bridge.postMessage({action:"ready"});
})();
