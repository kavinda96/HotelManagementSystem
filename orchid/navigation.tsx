import { sinhala, ui } from "./language";
import { Reservations } from "./Reservations";
import "./notifications.css";
import { Notifications } from "./Notifications";
import { Operations } from "./Operations";
import { useLayoutEffect, useState } from "react";
import { createPortal, flushSync } from "react-dom";
import { createRoot } from "react-dom/client";
import { ThemeSwitch } from "./ThemeSwitch";
import { Drawer, Icon, PageLink, type IconName } from "./Controls";
import { readWorkspace, type Workspace } from "./management";
import "./navigation.css";
import { PageMenu, recordVisit } from "./PageMenu";

const shortcuts: [string, IconName, string][] = [
  ["/Homepage/Index", "overview", "Overview"],
  ["/Calender/CalenderView", "calendar", "Calendar"],
  ["/Reserve/Index", "bookings", "Reservations"],
  ["/Reserve/Care", "rooms", "Rooms"],
  ["/Reserve/Guests", "guests", "Guests"]
];

// Only opaque booking numbers are retained for this tab and login scope.
// Billing authorizes the destination again on every visit.
function recentStays(): string[] {
  const scope = document.getElementById("keeper-main")?.dataset.preferences;
  if (!scope || document.querySelector<HTMLElement>("[data-orchid-shell]")?.dataset.canBill !== "yes") return [];
  const key = "keeper.stays." + scope;
  try {
    const visits: unknown = JSON.parse(sessionStorage.getItem(key) ?? "[]");
    const history = Array.isArray(visits) ? visits.filter(v => typeof v === "string" && /^\d+$/.test(v)) : [];
    const current = document.querySelector<HTMLElement>("[data-folio]")?.dataset.id;
    if (current && /^\d+$/.test(current)) history.unshift(current);
    const ids = [...new Set<string>(history)].slice(0,5);
    sessionStorage.setItem(key,JSON.stringify(ids));
    return ids;
  } catch { return []; }
}

function Shell({ model, rail }: {
  model: Workspace; rail: HTMLElement
}) {
  const [panel, setPanel] = useState<"pages" | "search" | "booking" | "actions" | null>(null);
  const links = model.sections.flatMap(group => group.links);
  const [recent] = useState(recentStays);
  const actions = [...(model.booking?.links ?? []), ...links.filter(link =>
    ["arrivals","departures","balances","maintenance"].includes(link.filter) ||
    ["/Availability/Index","/Reserve/Care","/Reserve/Guests"].includes(link.page))];
  useLayoutEffect(() => {
    recordVisit(model);
    function shortcut(e: KeyboardEvent) {
      if (e.altKey && !e.ctrlKey && !e.metaKey && !e.isComposing && e.code === "KeyQ" &&
          !document.querySelector("dialog[open],input:focus,textarea:focus,select:focus,[contenteditable]:focus") && actions.length) {
        e.preventDefault();
        setPanel("actions");
        return;
      }
      if (!(e.ctrlKey || e.metaKey) || e.key.toLowerCase() !== "k" || e.altKey || e.isComposing) return;
      if (document.querySelector("dialog[open]:not(.page-menu)")) return;
      e.preventDefault();
      setPanel(e.shiftKey ? "pages" : "search");
    }
    window.addEventListener("keydown", shortcut);
    return () => window.removeEventListener("keydown", shortcut);
  }, [model]);
  useLayoutEffect(() => {
    document.body.classList.add("orchid-active");
    delete document.documentElement.dataset.orchidBoot;
    return () => document.body.classList.remove("orchid-active");
  }, []);
  function openPages() {
    setPanel("pages");
  }

  return <>
    <Operations/>
    <Reservations model={model}/>
    {createPortal(<div className="orchid-rail">
      <svg aria-hidden="true" width="32" height="32" viewBox="0 0 34 34" fill="currentColor">
        <path d="M0 0h8v34H0z M11 16 24 0h10L20 16z M11 18h9l14 16H24z"/>
      </svg>
      {shortcuts.map(([path, icon, title]) => {
        const link = links.find(item => item.page === path && !item.filter);
        return link && <PageLink key={path} link={link}><Icon name={icon}/>{ui(title)}</PageLink>;
      })}
      <button type="button" onClick={openPages} aria-haspopup="dialog">
        <Icon name="more"/>{ui("All pages")}
      </button>
    </div>, rail)}
    <button type="button" className="orchid-pages" aria-haspopup="dialog" onClick={openPages}>
      <Icon name="more"/>{ui("All pages")}
    </button>
    {model.booking && <button type="button" className="orchid-book" aria-haspopup="dialog"
      aria-label={ui("New reservation")} onClick={() => { setPanel("booking"); }}>
      ＋ {sinhala ? ui("New reservation") : <>New<span> reservation</span></>}
    </button>}
    {actions.length > 0 && <button type="button" className="desk-actions" title={ui("Quick actions")+" · Alt+Q"}
      aria-label={ui("Quick actions")} aria-keyshortcuts="Alt+Q" aria-haspopup="dialog" onClick={() => setPanel("actions")}>
      <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinejoin="round" aria-hidden="true"><path d="M14 2 4 14h7l-1 8 10-12h-7z"/></svg>
    </button>}
    {panel==="actions" && createPortal(<Drawer title={ui("Quick actions")} close={()=>setPanel(null)}>
      <section className="quick-desk">{actions.map(link => <PageLink link={link} key={link.href}/>)}</section>
      {recent.length>0 && <section className="quick-desk"><h3>{ui("Recent reservations")}</h3>
        {recent.map(id => <a key={id} href={"/Billing?id="+id}>{ui("Reservation")} #{id}</a>)}
      </section>}
    </Drawer>,document.body)}
    <button className="orchid-search" type="button" aria-haspopup="dialog"
      aria-label={ui("Universal search")} aria-keyshortcuts="Control+k Meta+k" onClick={() => setPanel("search")}><Icon name="search"/></button>
    <Notifications/>
    <ThemeSwitch/>
    {panel === "booking" && model.booking && createPortal(
      <Drawer title={ui("New reservation")} close={() => setPanel(null)}>
        <section>{model.booking.links.map(link => <PageLink key={link.href} link={link}/>)}</section>
      </Drawer>, document.body)}
    {(panel === "pages" || panel === "search") && createPortal(
      <PageMenu key={panel} quick={panel === "search"} model={model} close={() => setPanel(null)}/>,
      document.body)}
  </>;
}

const host = document.querySelector<HTMLElement>("[data-orchid-shell]");
const rail = document.querySelector<HTMLElement>("[data-orchid-rail]");
const source = rail?.parentElement?.querySelector<HTMLElement>(".keeper-menu");
if (host && rail && source && typeof HTMLDialogElement !== "undefined"
    && getComputedStyle(host).getPropertyValue("--orchid-ready").trim() === "1") {
  try {
    const model = readWorkspace(host, source);
    const root = createRoot(host, { onUncaughtError: () => {
      document.body.classList.remove("orchid-active");
      delete document.body.dataset.orchid;
    } });
    flushSync(() => root.render(<Shell model={model} rail={rail}/>));
  } catch {
    console.warn("Orchid unavailable. Using classic navigation.");
  }
}
