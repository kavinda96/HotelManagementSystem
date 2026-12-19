import { useLayoutEffect, useState } from "react";
import { createPortal } from "react-dom";
import "./operations.css";

type Stay = { guest: string | null; rooms: string | null; url: string };
type Queue = { label: string; count: number; url: string; stays: Stay[] };
type DeskData = {
  date: string;
  queues: Queue[];
  conditions: { number: string | null; state: string }[];
  total: number;
  care: string | null;
};

function Desk({ data }: { data: DeskData }) {
  const [selected, select] = useState(0);
  const queue = data.queues[selected];
  return <>
    {queue && <section className="op-card">
      <header><h2>Today’s desk</h2><a href={queue.url}>All →</a></header>
      <small>{data.date}</small>
      <div className="op-switch" role="group" aria-label="Today's reservations">
        {data.queues.map((item, index) => <button type="button" key={item.label}
          aria-pressed={selected === index} onClick={() => select(index)}>
          {item.label} <b>{item.count}</b>
        </button>)}
      </div>
      <div aria-live="polite">
        {!queue.stays.length && <p>No reservations in this list.</p>}
        {queue.stays.map(stay => <a className="op-guest" href={stay.url} key={stay.url}>
          <strong>{stay.guest || "Guest"}</strong>
          <small>{stay.rooms?.trim() || "Unassigned"}</small>
        </a>)}
      </div>
      {queue.count > queue.stays.length &&
        <a className="op-all" href={queue.url}>View all {queue.count} →</a>}
    </section>}
    {data.care && <section className="op-card">
      <header><h2>Housekeeping</h2><a href={data.care}>View →</a></header>
      <small>{data.total} active rooms · Today</small>
      <div className="op-tiles">
        {data.conditions.map((room, i) => <div key={i} data-condition={room.state}>
          <b>{room.number}</b><span>{room.state}</span>
        </div>)}
      </div>
      {data.total > data.conditions.length && <a href={data.care}>See all rooms →</a>}
    </section>}
  </>;
}

function PlanTools({ planner }: { planner: HTMLElement }) {
  const [compact, setCompact] = useState(planner.dataset.planView === "overview");
  useLayoutEffect(() => {
    planner.classList.toggle("op-compact", compact);
    return () => planner.classList.remove("op-compact");
  }, [planner, compact]);
  return <button type="button" aria-pressed={compact}
    onClick={() => setCompact(!compact)}>Compact</button>;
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
      if (overview) overview.hidden = true;
    };
  }, [planner, tools, overview, desk]);

  return <>
    {planner && tools && createPortal(<PlanTools planner={planner}/>, tools)}
    {panel && desk && createPortal(<Desk data={desk}/>, panel)}
  </>;
}
