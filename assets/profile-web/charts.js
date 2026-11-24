"use strict";

// Charts share one scale, preserve gaps, and expose every recorded point to keyboard users.
function profileChart(points, options) {
  const namespace = "http://www.w3.org/2000/svg";
  const surface=document.createElement("div");
  surface.className="chart-surface";
  if(options.tone)surface.dataset.tone=options.tone;
  const reading=document.createElement("output");
  reading.className="chart-reading";reading.hidden=true;
  const svg = document.createElementNS(namespace, "svg");
  svg.setAttribute("class", "chart");
  svg.setAttribute("viewBox", "0 0 720 222");
  svg.setAttribute("role", "group");
  svg.setAttribute("aria-label", options.label);
  const known = points.filter(point => Number.isFinite(point.y) && Number.isFinite(point.x));
  if (!known.length) return null;
  const left = 73, right = 701, top = 19, bottom = 174;
  const maxX = Math.max(options.maxX || 0, ...points.map(point => point.x), 1);
  const high = Math.max(...known.map(point => point.y), 1);
  const step = 10 ** Math.floor(Math.log10(high / 3));
  const maxY = Math.ceil(high / step) * step;
  const xx = x => left + x / maxX * (right - left);
  const yy = y => bottom - y / maxY * (bottom - top);
  const integer = new Intl.NumberFormat(options.language, { maximumFractionDigits: 1, notation: "compact" });
  function element(kind, attributes, text) {
    const part = document.createElementNS(namespace, kind);
    for (const [key, value] of Object.entries(attributes)) part.setAttribute(key, value);
    if (text !== undefined) part.textContent = text;
    return part;
  }
  for (let i = 0; i <= 4; i++) {
    const value = i * maxY / 4, at = yy(value);
    svg.append(element("line", { x1: left, y1: at, x2: right, y2: at, class: i === 0 ? "axis" : "gridline" }),
      element("text", { x: left - 10, y: at + 4, "text-anchor": "end" }, integer.format(value)));
  }
  svg.append(element("line", { x1: left, y1: top, x2: left, y2: bottom, class: "axis" }));
  for (const value of [...new Set(options.xTicks ?? Array.from({length:5},(_,i)=>Math.round(i*maxX/4)))]) {
    svg.append(element("text", { x: xx(value), y: 195, "text-anchor": "middle" }, options.formatX(value)));
  }
  svg.append(element("text", { x: left, y: 218 }, options.axis));
  const segments=[];
  let run=[];
  for(const point of points){
    if(Number.isFinite(point.y)&&Number.isFinite(point.x))run.push(point);
    else if(run.length){segments.push(run);run=[];}
  }
  if(run.length)segments.push(run);
  for(const segment of segments){
    const trace=segment.map(({x,y})=>xx(x)+" "+yy(y)).join(" L ");
    if(segment.length>1){
      const first=segment[0], last=segment[segment.length-1];
      svg.append(element("path",{d:"M "+xx(first.x)+" "+bottom+" L "+trace+" L "+xx(last.x)+" "+bottom+" Z",class:"area"}));
    }
    svg.append(element("path",{d:"M "+trace,class:"trend"}));
  }
  const detailed=new Intl.NumberFormat(options.language,{maximumFractionDigits:2});
  for (const point of known) {
    const description = point.hint + " · " + detailed.format(point.y) + " " + options.unit;
    const outcome=point.outcome===true?" win":point.outcome===false?" loss":"";
    const dot = element("circle", { cx: xx(point.x), cy: yy(point.y), r: 5, class: "datum"+outcome,
      tabindex: 0, "aria-label": description });
    const show=()=>{reading.textContent=description;reading.hidden=false;};
    const hide=()=>{reading.hidden=true;};
    dot.addEventListener("pointerenter",show);
    dot.addEventListener("pointerleave",()=>{if(document.activeElement!==dot)hide();});
    dot.addEventListener("focus",show);dot.addEventListener("blur",hide);
    if(point.match&&options.open){
      dot.setAttribute("role","button");
      dot.classList.add("interactive");
      dot.addEventListener("click",()=>options.open(point.match));
      dot.addEventListener("keydown",event=>{
        if(event.key==="Enter"||event.key===" "){event.preventDefault();options.open(point.match);}
      });
    }
    svg.append(dot);
  }
  surface.append(svg,reading);
  return surface;
}
