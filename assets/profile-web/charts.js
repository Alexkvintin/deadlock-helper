"use strict";

// Charts share one scale, preserve gaps, and expose every recorded point to keyboard users.
function profileChart(points, options) {
  const namespace = "http://www.w3.org/2000/svg";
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
  for (let i = 0; i <= 4; i++) {
    const value = Math.round(i * maxX / 4);
    svg.append(element("text", { x: xx(value), y: 195, "text-anchor": "middle" }, options.formatX(value)));
  }
  svg.append(element("text", { x: left, y: 218 }, options.axis));
  let path = "", continued = false;
  for (const point of points) {
    if (!Number.isFinite(point.y)) { continued = false; continue; }
    path += (continued ? " L " : " M ") + xx(point.x) + " " + yy(point.y);
    continued = true;
  }
  svg.append(element("path", { d: path, class: "trend" }));
  for (const point of known) {
    const description = point.hint + " · " + integer.format(point.y) + " " + options.unit;
    const dot = element("circle", { cx: xx(point.x), cy: yy(point.y), r: 4, class: "datum", tabindex: 0, "aria-label": description });
    dot.append(element("title", {}, description));
    svg.append(dot);
  }
  return svg;
}
