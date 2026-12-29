import { ui } from "./language";
import { MenuIcon } from "./MenuIcon";
import { useRecords, RecordResults } from "./RecordResults";
import { useLayoutEffect, useRef, useState } from "react";
import { Icon, PageLink } from "./Controls";
import type { Workspace, Destination } from "./management";
import "./page-menu.css";

function storageKey(kind: string) {
  const data = document.querySelector<HTMLElement>("[data-orchid-shell]")?.dataset.notifications;
  const scope = JSON.parse(data || "{}")?.scope;
  return scope ? "keeper.menu." + scope + "." + kind : null;
}
function read(kind: string): string[] {
  try {
    const key = storageKey(kind);
    const list = key && JSON.parse(localStorage.getItem(key) || "[]");
    if (Array.isArray(list)) return list.filter(x => typeof x === "string");
  } catch { /* Private browsing or malformed preferences */ }
  return [];
}
function write(kind: string, values: string[]) {
  try {
    const key = storageKey(kind);
    if (key) localStorage.setItem(key, JSON.stringify(values));
  } catch { /* Navigation still works without storage. */ }
}
const id = (link: Destination) => link.page + "#" + link.filter;
export function recordVisit(model: Workspace) {
  const link = model.sections.flatMap(s => s.links).find(l => l.current && l.page === model.route);
  if (link) write("recent", [...new Set([id(link), ...read("recent")])].slice(0, 6));
}
export function PageMenu({quick, model, close}: {quick: boolean; model: Workspace; close: () => void}) {
  const dialog = useRef<HTMLDialogElement>(null);
  const [term, setTerm] = useState("");
  const [stars, setStars] = useState(() => read("stars"));
  const query = term.toLowerCase().trim();
  const links = model.sections.flatMap(group => group.links);
  const allowed = new Map(links.map(l => [id(l), l]));
  const canSearch = links.some(link => link.page === "/Reserve/Guests");
  const {data, notice} = useRecords(term.trim(), quick && canSearch);
  const sections = model.booking ? [...model.sections, model.booking] : model.sections;
  const groups = (quick && !query ? [] : sections).map(group => ({
    name: group === model.booking ? "Quick actions" : group.name,
    items: group.links.filter(link => {
      const alias = link.page === "/TypeRates" ? "room pricing" : "";
      return [group.name, ui(group.name), link.label, alias].join(" ").toLowerCase().includes(query);
    })
  })).filter(g => g.items.length);

  useLayoutEffect(() => {
    const el = dialog.current!;
    const anchor = document.querySelector<HTMLElement>("#mainnavbar .orchid-search");
    function position() {
      if (!quick || !anchor) return;
      const box = anchor.getBoundingClientRect();
      const top = box.bottom + 8;
      el.style.top = top + "px";
      el.style.left = Math.max(8, Math.min(innerWidth - el.offsetWidth - 8,
        box.left + box.width / 2 - el.offsetWidth / 2)) + "px";
      el.style.maxHeight = "calc(100dvh - " + (top + 10) + "px)";
    }
    el.showModal();
    position();
    el.querySelector("input")?.focus();
    window.addEventListener("resize", position);
    return () => { window.removeEventListener("resize", position); el.close(); };
  }, [quick]);

  function shortcuts(title: string, keys: string[]) {
    const items = keys.flatMap(key => allowed.get(key) ?? []);
    return items.length > 0 && <div className="pm-shortcuts"><strong><MenuIcon name={title}/>{ui(title)}</strong>
      {items.map(link => <PageLink key={id(link)} link={link}/>)}</div>;
  }
  function toggle(key: string) {
    const next = stars.includes(key) ? stars.filter(k => k !== key) : [...stars, key];
    setStars(next);
    write("stars", next);
  }
  return <dialog ref={dialog} className={"page-menu " + (quick ? "pm-quick" : "pm-all")}
    aria-label={ui(quick ? "Universal search" : "All pages")} onCancel={close}
    onClick={e => {
      if (e.target !== e.currentTarget) return;
      const b = e.currentTarget.getBoundingClientRect();
      if (e.clientX < b.left || e.clientX > b.right || e.clientY < b.top || e.clientY > b.bottom) close();
    }}
    onKeyDown={e => {
      if (e.nativeEvent.isComposing) return;
      const items = Array.from(e.currentTarget.querySelectorAll("a"));
      const index = items.indexOf(e.target as HTMLAnchorElement);
      if (e.key === "Escape") { e.preventDefault(); close(); }
      if (e.key === "Enter" && e.target instanceof HTMLInputElement && notice !== "Searching…") items[0]?.click();
      if (items.length && (e.key === "ArrowDown" || e.key === "ArrowUp")) {
        e.preventDefault();
        const next = e.key === "ArrowDown" ? index + 1 : index < 0 ? -1 : index - 1;
        items[(next + items.length) % items.length]?.focus();
      }
    }}>
    {!quick && <div className="pm-title"><Icon name="overview"/>{ui("All pages")}</div>}
    <div className="pm-find"><Icon name="search"/>
      <input aria-label={ui(quick ? "Universal search" : "Filter navigation")} type="search"
        maxLength={100} autoComplete="off" spellCheck={false}
        placeholder={ui(quick && canSearch ? "Guest, booking, room or page" : "Search pages and actions")}
        value={term} onChange={e => {setTerm(e.target.value); dialog.current!.querySelector(".pm-scroll")!.scrollTop = 0;}}/>
      <button type="button" aria-label={ui("Close")} onClick={close}>{quick ? "Esc" : "×"}</button>
    </div>
    <div className="pm-scroll">
      {!query && !quick && (shortcuts("Favourites", stars) ||
        <div className="pm-shortcuts"><strong><MenuIcon name="Favourites"/>{ui("Favourites")}</strong> Star a page to pin it here.</div>)}
      {!quick && !query && shortcuts("Recent", read("recent").filter(k => !allowed.get(k)?.current).slice(0,5))}
      {quick && !query && shortcuts("Favourites", stars)}
      {quick && !query && <p>{canSearch ? "Search by name, phone, booking number, reference, room number or page." : "Type to find a page or action."}</p>}
      {notice && <p role="status">{ui(notice)}</p>}
      {query && !notice && !groups.length && !data?.guests.length && !data?.stays.length &&
        <p role="status">{ui(quick ? "No matches found" : "No matching pages")}</p>}
      <div className="pm-groups">
        {data && <RecordResults data={data}/>}
        {groups.map(group => <section key={group.name}>
          <h3>{!quick && <span className="pm-symbol"><MenuIcon name={group.name}/></span>}{ui(group.name)}</h3>
          {group.items.map(link => <div className="pm-row" key={link.href}>
            <PageLink link={link}/>
            {!quick && link.page && <button type="button" aria-label={ui("Favourite") + " " + link.label}
              aria-pressed={stars.includes(id(link))} onClick={() => toggle(id(link))}>
              <MenuIcon name="Favourites"/>
            </button>}
          </div>)}
        </section>)}
      </div>
    </div>
    <div className="pm-help">{quick ? "Ctrl+Shift+K All pages　 ↑ ↓ Navigate　 Enter Open　 Esc Close" : <><kbd>↑</kbd><kbd>↓</kbd> Navigate <kbd>Enter</kbd> Open <kbd>Esc</kbd> Close</>}</div>
  </dialog>;
}
