import { useLayoutEffect } from "react";
import type { Workspace } from "./management";
import "./management.css";

export const managementPages = new Map<string, string>([
  ["/Catalogue", "rooms"], ["/Inventory", "rooms"],
  ["/Availability/Index", "availability"], ["/PropertySettings", "settings"],
  ["/RatePlans", "pricing"],
  ["/TypeRates", "pricing"], ["/Occasions", "pricing"]
]);
for (const page of ["Units","Types","Occupancy","Facilities","Create","Edit"])
  managementPages.set("/Accommodation/" + page, "rooms");

const directories = new Map([["FoodData", "food item"], ["BeverageData", "beverage"], ["ThirdParty", "partner"]]);
for (const directory of directories.keys())
  for (const page of ["Index","Create","Edit","Details","Delete"])
    managementPages.set("/" + directory + "/" + page, page === "Index" ? "directory" : "record");

export function ManagementTools({ main, route, model }: { main: HTMLElement; route: string; model: Workspace }) {
  const kind = managementPages.get(route);
  const [, directory = "", action = ""] = route.split("/");
  const noun = directories.get(directory);
  useLayoutEffect(() => {
    if (kind !== "record" || !noun) return;
    const title = main.querySelector("h1");
    if (!title || title.children.length || title.textContent?.trim() !== action) return;
    const original = title.textContent;
    title.textContent = action === "Details" ? noun.charAt(0).toUpperCase() + noun.slice(1) + " details" : action + " " + noun;
    const label = main.querySelector<HTMLElement>(":scope > h4, :scope > div > h4");
    const redundant = label && !label.hidden && /^(Food|Beverage|ThirdPartyHandlers)$/.test(label.textContent?.trim() ?? "");
    if (redundant) label.hidden = true;
    return () => {
      title.textContent = original;
      if (redundant) label.hidden = false;
    };
  }, [kind, action, noun]);

  if (kind === "record") {
    const back = model.sections.flatMap(s => s.links).find(link => link.page === "/" + directory + "/Index");
    return back ? <a className="mg-back" href={back.href}>← {back.label}</a> : null;
  }
  if (kind !== "settings" || main.querySelector(".op-settings")) return null;
  const headings = Array.from(main.querySelectorAll("h2")).filter(h => !h.closest("[hidden],details"));
  return headings.length > 1 ? <nav className="stay-index" aria-label="Page sections">
    {headings.map((h,i) => <button type="button" key={i} onClick={() => {
      h.tabIndex = -1;
      h.focus({preventScroll:true});
      h.scrollIntoView({block:"start"});
    }}>{h.textContent}</button>)}
  </nav> : null;
}
