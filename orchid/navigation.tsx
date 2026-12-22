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

const shortcuts: [string, IconName, string][] = [
  ["/Homepage/Index", "overview", "Overview"],
  ["/Calender/CalenderView", "calendar", "Calendar"],
  ["/Reserve/Index", "bookings", "Reservations"],
  ["/Reserve/Care", "rooms", "Rooms"],
  ["/Reserve/Guests", "guests", "Guests"]
];

function Shell({ model, rail }: {
  model: Workspace; rail: HTMLElement
}) {
  const [panel, setPanel] = useState<"pages" | "booking" | null>(null);
  const [term, setTerm] = useState("");
  const links = model.sections.flatMap(group => group.links);
  const query = term.trim().toLowerCase();
  const groups = panel === "booking" && model.booking ? [model.booking] : model.sections;
  const results = groups.map(group => ({
    ...group,
    links: group.links.filter(link =>
      (group.name + " " + link.label).toLowerCase().includes(query))
  })).filter(group => group.links.length);

  useLayoutEffect(() => {
    document.body.classList.add("orchid-active");
    delete document.documentElement.dataset.orchidBoot;
    return () => document.body.classList.remove("orchid-active");
  }, []);
  function openPages() {
    setTerm("");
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
        return link && <PageLink key={path} link={link}><Icon name={icon}/>{title}</PageLink>;
      })}
      <button type="button" onClick={openPages} aria-haspopup="dialog">
        <Icon name="more"/>All pages
      </button>
    </div>, rail)}
    <button type="button" className="orchid-pages" aria-haspopup="dialog" onClick={openPages}>
      <Icon name="more"/>All pages
    </button>
    {model.booking && <button type="button" className="orchid-book" aria-haspopup="dialog"
      aria-label="New reservation" onClick={() => { setTerm(""); setPanel("booking"); }}>
      ＋ New<span> reservation</span>
    </button>}
    <button className="orchid-search" type="button" aria-haspopup="dialog"
      aria-label="Find a page" onClick={openPages}><Icon name="search"/></button>
    <Notifications/>
    <ThemeSwitch/>
    {panel && createPortal(<Drawer title={panel === "pages" ? "All pages" : "New reservation"}
      close={() => setPanel(null)}>
      {panel === "pages" && <input type="search" value={term} placeholder="Find a page"
        aria-label="Filter navigation" onChange={event => setTerm(event.target.value)}/>}
      {!results.length && <p role="status">No matching pages</p>}
      {results.map(group => <section key={group.name}>
        {panel === "pages" && <h3>{group.name}</h3>}
        {group.links.map(link => <PageLink key={link.href} link={link}/>)}
      </section>)}

    </Drawer>, document.body)}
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
