import { ui } from "./language";
import { useEffect, useState } from "react";

type Hit = { id: string | number; label: string };
type Matches = { canBill?: boolean; guests: Hit[]; stays: Hit[] };
type State = { query: string; data?: Matches; error?: boolean };

export function useRecords(query: string, enabled: boolean) {
  const [state, setState] = useState<State>();
  const active = enabled && (query.length >= 2 || /^\d$/.test(query));
  useEffect(() => {
    if (!active) return;
    const controller = new AbortController();
    const timer = window.setTimeout(async () => {
      try {
        const token = document.querySelector<HTMLInputElement>(
          "form[data-logout] input[name=__RequestVerificationToken]")?.value;
        if (!token) throw Error();
        const response = await fetch("/Reserve/Guests?handler=Search", {
          method: "POST", cache: "no-store", signal: controller.signal,
          body: new URLSearchParams({term: query, quick: "true", __RequestVerificationToken: token})
        });
        if (!response.ok || response.redirected) throw Error();
        const data: Matches = await response.json();
        if (!Array.isArray(data.guests) || !Array.isArray(data.stays)) throw Error();
        if (!controller.signal.aborted) setState({query, data});
      } catch {
        if (!controller.signal.aborted) setState({query, error:true});
      }
    }, 260);
    return () => { clearTimeout(timer); controller.abort(); };
  }, [active, query]);
  if (!active) return {};
  if (state?.query !== query) return {notice:"Searching…"};
  if (state.error) return {notice:"Record search unavailable. Try again or refresh."};
  return {data:state.data};
}

export function RecordResults({data}: {data: Matches}) {
  return <>
    {data.stays.length > 0 && <section>
      <h3>{ui("Reservations")}</h3>
      {data.stays.map(hit => <div className="pm-row" key={hit.id}>
        <a data-open-stay={hit.id} href={(data.canBill ? "/Billing?id=" : "/Reserve/Details?id=") + encodeURIComponent(hit.id)}>{hit.label}</a>
      </div>)}
    </section>}
    {data.guests.length > 0 && <section>
      <h3>{ui("Guests")}</h3>
      {data.guests.map(hit => <div className="pm-row" key={hit.id}>
        <a href={"/Reserve/Guests?id=" + encodeURIComponent(hit.id)}>{hit.label}</a>
      </div>)}
    </section>}
  </>;
}
