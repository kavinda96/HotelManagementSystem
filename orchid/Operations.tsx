import { ui, sinhala } from "./language";
import { useLayoutEffect, useState } from "react";
import { createPortal } from "react-dom";
import "./operations.css";

type Stay = { id?: number; guest: string | null; rooms: string | null; url: string };
type Queue = { label: string; count: number; url: string; stays: Stay[] };
type DeskData = {
  date: string;
  queues: Queue[];
  conditions: { number: string | null; state: string }[];
  total: number;
  late?: number;
  lateUrl?: string;
  maintenance?: number;
  care: string | null;
};

function Desk({ data }: { data: DeskData }) {
  const [selected, select] = useState(0);
  const [condition, filter] = useState("");
  const [page, setPage] = useState(0);
  const scope = document.getElementById("keeper-main")?.dataset.preferences;
  const key = "keeper.board." + scope;
  const [size, setSize] = useState(() => {
    try {
      const saved = scope ? Number(localStorage.getItem(key)) : 10;
      return [5,10,25,50,100].includes(saved) ? saved : 10;
    } catch { return 10; }
  });
  const tonight = document.querySelectorAll("#planner tr[data-unit] .night.now");
  const free = Array.from(tonight).filter(cell => cell.getAttribute("data-open-night") === "yes").length;
  const dirty = data.conditions.filter(room => room.state === "Dirty").length;
  const occupied = data.conditions.filter(room => room.state === "Occupied").length;
  const states = Array.from(new Set(data.conditions.map(room => room.state)));
  const rooms = data.conditions.filter(room => !condition || room.state === condition);
  function locate(number: string | null) {
    const input = document.querySelector<HTMLInputElement>("#planner #findRoom");
    const category = document.querySelector<HTMLSelectElement>("#planner #category");
    if (!input || !number) return;
    if (category) {
      category.selectedIndex = 0;
      category.dispatchEvent(new Event("change", { bubbles: true }));
    }
    input.value = input.value === number ? "" : number;
    input.dispatchEvent(new Event("input", { bubbles: true }));
    input.focus();
    input.select();
  }
  const queue = data.queues[selected];
  return <>
    {queue && <section className="op-card">
      <header><h2>{ui("Today’s desk")}</h2><a href={queue.url}>{ui("All →")}</a></header>
      <small>{data.date}</small>
      {data.lateUrl && <a className="desk-alert" href={data.lateUrl}>{ui("Overdue arrivals")} · {data.late} →</a>}
      {!!data.maintenance && <p className="desk-alert">{ui("Maintenance today")} · {data.maintenance}</p>}
      <div className="op-switch" role="group" aria-label={ui("Today's reservations")}>
        {data.queues.map((item, index) => <button type="button" key={ui(item.label)}
          aria-pressed={selected === index} onClick={() => select(index)}>
          {ui(item.label)} <b>{item.count}</b>
        </button>)}
      </div>
      <div aria-live="polite">
        {!queue.stays.length && <p>{ui("No reservations in this list.")}</p>}
        {queue.stays.map(stay => <a className="op-guest" data-open-stay={stay.id} href={stay.url} key={stay.url}>
          <strong>{stay.guest || ui("Guest")}</strong>
          <small>{stay.rooms?.trim() || (sinhala?"පවරා නැත":"Unassigned")}</small>
        </a>)}
      </div>
      {queue.count > queue.stays.length &&
        <a className="op-all" href={queue.url}>{sinhala?"සියල්ල බලන්න":"View all"} {queue.count} →</a>}
    </section>}
    {data.care && <section className="op-card">
      <header><h2>{ui("Room board")}</h2><a href={data.care}>{ui("Housekeeping")} →</a></header>
      <div className="op-occupancy">
        <div><b>{ui("Today’s occupancy")}</b>
          <strong>{data.total ? (occupied / data.total).toLocaleString("en", {style:"percent", maximumFractionDigits:1}) : "—"}</strong>
        </div>
        <small>{sinhala ? "සක්‍රිය කාමර "+data.total+" න් "+occupied+" ක් භාවිතයේ" : occupied+" of "+data.total+" active rooms occupied"}</small>
        {data.total > 0 && <progress aria-label={ui("Today’s occupancy")} value={occupied} max={data.total}/>}
      </div>
      {tonight.length > 0 && <div className="desk-tonight">
        <span title={ui("Check availability before booking")}>{ui("Available tonight")} <b>{free}</b></span>
        <a href={data.care}>{ui("Needs cleaning")} <b>{dirty}</b></a>
      </div>}
      <div className="op-filters" role="group" aria-label={ui("Filter room board")}>
        {["", ...states].map(state => <button type="button" key={state} aria-pressed={condition === state}
          onClick={() => { filter(state); setPage(0); }}>{ui(state || "All")} <b>{state ? data.conditions.filter(r => r.state === state).length : data.total}</b></button>)}
      </div>
      <div className="op-tiles">
        {rooms.slice(page * size, (page + 1) * size).map((room, i) => <button type="button" key={i} data-condition={room.state}
          disabled={!room.number} title={ui("Filter the calendar by room")} onClick={() => locate(room.number)}>
          <b>{room.number}</b><span>{ui(room.state)}</span>
        </button>)}
      </div>
      {rooms.length > 5 && <nav className="kp-pages" aria-label={ui("Room board")}>
        <label>{ui("Rows")}<select aria-label={ui("Rows per page")} value={size}
          onChange={e => { setSize(Number(e.target.value)); setPage(0);
            try { if(scope) localStorage.setItem(key,e.target.value); } catch { /* optional */ } }}>
          {[5,10,25,50,100].map(n => <option key={n}>{n}</option>)}
        </select></label>
        <button type="button" disabled={!page} aria-label={ui("Previous")} onClick={() => setPage(page-1)}>‹</button>
        <b aria-live="polite">{page+1} / {Math.ceil(rooms.length/size)}</b>
        <button type="button" disabled={(page+1)*size >= rooms.length} aria-label={ui("Next")} onClick={() => setPage(page+1)}>›</button>
      </nav>}
      {data.total > data.conditions.length && <a href={data.care}>{ui("See all rooms →")}</a>}
    </section>}
  </>;
}

function PlanTools({ planner }: { planner: HTMLElement }) {
  const key = "keeper.plan.compact." + planner.dataset.planView;
  const [compact, setCompact] = useState(() => {
    const fallback = planner.dataset.planView === "overview";
    try { return (localStorage.getItem(key) ?? String(fallback)) === "true"; }
    catch { return fallback; }
  });
  useLayoutEffect(() => {
    planner.classList.toggle("op-compact", compact);
    return () => planner.classList.remove("op-compact");
  }, [planner, compact]);
  return <button type="button" aria-pressed={compact}
    onClick={() => {
      setCompact(!compact);
      try { localStorage.setItem(key, String(!compact)); } catch { /* optional */ }
    }}>{ui("Compact")}</button>;
}

export function Operations() {
  const planner = document.getElementById("planner");
  const tools = planner?.querySelector("[data-plan-tools]");
  const overview = document.querySelector<HTMLElement>(".orchid-overview");
  const panel = overview?.querySelector<HTMLElement>("[data-desk]");
  const [desk] = useState<DeskData | null>(() =>
    panel?.dataset.desk ? JSON.parse(panel.dataset.desk) : null);

  useLayoutEffect(() => {
    if (!planner || !tools) return;
    document.body.classList.add("orchid-planning");
    if (overview && desk) overview.hidden = false;
    return () => {
      document.body.classList.remove("orchid-planning");

    };
  }, [planner, tools, overview, desk]);

  return <>
    {planner && tools && createPortal(<PlanTools planner={planner}/>, tools)}
    {panel && desk && createPortal(<Desk data={desk}/>, panel)}
  </>;
}
