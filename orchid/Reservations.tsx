import { ui } from "./language";
import { useLayoutEffect, useState } from "react";
import { createPortal } from "react-dom";
import type { Workspace } from "./management";
import "./reservations.css";
import "./stay.css";
import { managementPages, ManagementTools } from "./ManagementTools";

const workspaces = new Map([
  ["/Reserve/Guests", "guests"], ["/Billing/Index", "billing"],
  ["/Finance", "finance"], ["/Reserve/Day", "day"]
]);

// A local index of server-rendered sections. Never infer a grant or recreate a form.
function SectionIndex({ main }: { main: HTMLElement }) {
  const headings = Array.from(main.querySelectorAll<HTMLElement>("h2"))
    .filter(h => !h.closest("[hidden],details:not([open])"));
  if (headings.length < 2) return null;
  return <nav className="stay-index" aria-label="Jump to section">
    {headings.map((heading, i) => <button key={i} type="button" onClick={() => {
      heading.tabIndex = -1;
      heading.focus({ preventScroll: true });
      heading.scrollIntoView({ block: "start" });
    }}>{heading.textContent}</button>)}
  </nav>;
}

const grid = "/Reserve/Index";
const final = "/Finalized/Index";
const dates = {
  "/Reserve/Create": ["#checkInDate", "#checkOutDate"],
  "/Reserve/Builder": ["#d0", "#d1"],
  "/Reserve/Mixed": ["input[name=start]", "input[name=end]"],
  "/Reserve/Blocks": ["input[name=start]", "input[name=end]"],
  "/Reserve/Agreements": ["#Arrival", "#Departure"]
} as const;
const routes = new Set([grid, final, "/Reserve/Care", "/Reserve/Holds", "/Reserve/Tentative",
  "/Reserve/Edit", "/Reserve/Amend", "/Reserve/Delete", "/Reserve/Details", ...Object.keys(dates)]);

const bookingPages = new Set(["/Reserve/Create", "/Reserve/Builder", "/Reserve/Mixed", "/Reserve/Blocks"]);

function Views({ model }: { model: Workspace }) {
  const lists = [grid, "/Reserve/Holds", "/Reserve/Tentative", final];
  const review = model.route === "/Reserve/Delete";
  const list = review || lists.includes(model.route);
  if (!list && !bookingPages.has(model.route)) return null;
  const links = model.sections.flatMap(section => section.links);
  const labels: Record<string, string> = {
    "": "All stays", arrivals: "Arrivals", departures: "Departures",
    inHouse: "In house", showUpcoming: "Upcoming", showTPB: "Partners"
  };
  const views = links.filter(link => lists.includes(link.page));
  views.sort((a,b) => lists.indexOf(a.page) - lists.indexOf(b.page) ||
    Number(!!a.filter) - Number(!!b.filter));
  const selected = new URLSearchParams(location.search).get("view");
  for (const a of document.querySelectorAll<HTMLAnchorElement>("[data-release-tabs] a[data-review]")) {
    views.push({ page: "/Reserve/Delete", label: a.textContent ?? "", href: a.href,
      filter: "", current: review && selected === a.dataset.review });
  }
  const destinations = list ? views : model.booking?.links ?? [];
  if (!destinations.length) return null;
  return <nav className="rs-views" aria-label={list ? "Reservation views" : "Booking methods"}>
    {destinations.map(link => {
      const active = list ? (link.page === "/Reserve/Delete" ? link.current : link.page === grid ? !review && link.current : link.page === model.route) : new URL(link.href).pathname === location.pathname;
      return <a key={link.href} href={link.href} aria-current={active ? "page" : undefined}>
        {ui(list ? (link.page === final ? "Finalized" : link.page !== grid ? link.label : labels[link.filter] ?? link.label) : link.label)}
      </a>;
    })}
  </nav>;
}

// The grid remains the sole owner of its GET filters, sorting and pagination.
function StatusFilters({ field }: { field: HTMLSelectElement }) {
  const [value, setValue] = useState(field.value);
  useLayoutEffect(() => {
    const sync = () => setValue(field.value);
    field.addEventListener("change", sync);
    return () => field.removeEventListener("change", sync);
  }, [field]);
  return <div className="rs-status" role="group" aria-label="Filter by reservation status">
    {Array.from(field.options, option =>
      <button key={option.value} type="button" aria-pressed={value === option.value}
        onClick={() => {
          field.value = option.value;
          setValue(field.value);
          field.form?.requestSubmit();
        }}>{option.text}</button>)}
  </div>;
}

function StaySummary({ route, main }: { route: keyof typeof dates; main: HTMLElement }) {
  const [summary, setSummary] = useState("");
  useLayoutEffect(() => {
    const [arrival, departure] = dates[route];
    const from = main.querySelector<HTMLInputElement>(arrival);
    const to = main.querySelector<HTMLInputElement>(departure);
    if (!from || !to) return;
    function refresh() {
      if (!from || !to) return;
      const parts: string[] = [];
      // These are civil dates. Do not shift the hotel day to the browser's time zone.
      const start = from.value.slice(0,10);
      const end = to.value.slice(0,10);
      const nights = (Date.parse(end) - Date.parse(start)) / 86400000;
      if (Number.isInteger(nights)) {
        parts.push(nights > 0 ? nights + (nights === 1 ? " night" : " nights") :
          "Choose a departure after arrival");
      } else parts.push("Select stay dates");
      if (route === "/Reserve/Mixed") parts.unshift("Shared dates");
      const selector = route === "/Reserve/Blocks" ? "[name=units]" :
        route === "/Reserve/Mixed" ? "[name=selected]" :
        route === "/Reserve/Create" ? "#availableRooms [name=SelectedRoomIds]" : "";
      if (selector && main.querySelector(selector))
        parts.push(main.querySelectorAll(selector + ":checked").length + " selected");
      setSummary(parts.join(" · "));
    }
    refresh();
    main.addEventListener("input", refresh);
    main.addEventListener("change", refresh);
    window.addEventListener("pageshow", refresh);
    const observer = new MutationObserver(refresh);
    main.querySelectorAll("#availableRooms, #message, #remaining").forEach(element =>
      observer.observe(element, { childList: true, subtree: true }));
    return () => {
      observer.disconnect();
      main.removeEventListener("input", refresh);
      main.removeEventListener("change", refresh);
      window.removeEventListener("pageshow", refresh);
    };
  }, [route, main]);
  return summary ? <output className="rs-summary">{summary}</output> : null;
}

function QuickPath({ main }: { main: HTMLElement }) {
  const panels = Array.from(main.querySelectorAll<HTMLElement>(".quick form > .op-panel"));
  if (!panels.length) return null;
  return <nav className="rs-path" aria-label="Quick booking sections">
    {panels.map((panel, i) =>
      <button key={i} type="button" onClick={() => {
        const heading = panel.querySelector("h2");
        if (heading) {
          heading.tabIndex = -1;
          heading.focus({ preventScroll: true });
        }
        panel.scrollIntoView({ block: "start" });
      }}><span>{i + 1}</span>{panel.querySelector("h2")?.textContent}</button>)}
  </nav>;
}

function Deadlines({ main, tentative }: { main: HTMLElement; tentative: boolean }) {
  const [summary, setSummary] = useState({ count: 0, soon: 0 });
  useLayoutEffect(() => {
    function count() {
      const cards = main.querySelectorAll(tentative ? "article[data-state=Held]" :
        "article[data-left]:not([data-urgency=expired])");
      const soon = Array.from(cards).filter(card => card.matches(
        tentative ? "[data-urgent=true]" : "[data-urgency=soon]")).length;
      setSummary(previous => previous.count === cards.length && previous.soon === soon
        ? previous : { count: cards.length, soon });
    }
    count();
    const observer = new MutationObserver(count);
    observer.observe(main, { subtree: true, attributes: true,
      attributeFilter: ["data-urgency", "data-state", "data-urgent"] });
    return () => observer.disconnect();
  }, [main, tentative]);
  return <div className="rs-deadlines">
    <strong>{summary.count} active on this page</strong>
    <span data-warning={summary.soon > 0}>{summary.soon} expiring within {tentative ? "1 hour" : "2 minutes"}</span>
  </div>;
}

export function Reservations({ model }: { model: Workspace }) {
  const slot = document.querySelector<HTMLElement>("[data-reservation-tools]");
  const main = slot?.closest("main");
  const route = model.route;
  const management = managementPages.get(route);
  const workspace = workspaces.get(route) ?? management;
  const active = routes.has(route) || !!workspace;
  useLayoutEffect(() => {
    if (!active || !main) return;
    main.classList.add("orchid-reservations");
    if (workspace) main.dataset.stay = workspace;
    // Keep the selected destination visible without moving the document or focus.
    const tabs = main.querySelectorAll<HTMLElement>(".rs-views,.ac-tabs,.op-tabs,.fo-nav");
    const reveal = () => tabs.forEach(row => {
      if (!row.clientWidth || row.scrollWidth <= row.clientWidth) return;
      const selected = row.querySelector<HTMLElement>('a[aria-current="page"]');
      if (!selected) return;
      const box = row.getBoundingClientRect();
      const item = selected.getBoundingClientRect();
      if (item.left < box.left || item.right > box.right) {
        row.scrollLeft += (item.left + item.right - box.left - box.right) / 2;
      }
    });
    const changes = new MutationObserver(reveal);
    const sizes = new ResizeObserver(reveal);
    tabs.forEach(row => {
      sizes.observe(row);
      changes.observe(row, { subtree: true, attributes: true, attributeFilter: ["aria-current"] });
    });
    reveal();
    const bars = main.querySelectorAll<HTMLProgressElement>(".keeper-pickup");
    bars.forEach(element => element.hidden = false);
    return () => {
      changes.disconnect();
      sizes.disconnect();
      delete main.dataset.stay;
      main.classList.remove("orchid-reservations");
      bars.forEach(element => element.hidden = true);
    };
  }, [main, active, workspace]);

  if (!slot || !main || !active) return null;
  if (management) return createPortal(<ManagementTools main={main} route={route} model={model}/>, main.querySelector("[data-settings-index]") ?? slot);
  if (workspace) return workspace === "guests" || workspace === "finance"
    ? createPortal(<SectionIndex main={main}/>, slot) : null;
  const state = main.querySelector<HTMLSelectElement>(".kg-tools select[name=state]");
  const target = main.querySelector(".kg-tools") ?? main.querySelector(".op-head") ?? slot;
  return <>
    {createPortal(<Views model={model}/>, slot)}
    {(route === "/Reserve/Holds" || route === "/Reserve/Tentative") &&
      createPortal(<Deadlines main={main} tentative={route === "/Reserve/Tentative"}/>, slot)}
    {state && createPortal(<StatusFilters field={state}/>, target)}
    {route in dates && createPortal(
      <StaySummary route={route as keyof typeof dates} main={main}/>, target)}
    {route === "/Reserve/Create" && createPortal(<QuickPath main={main}/>, slot)}
  </>;
}
