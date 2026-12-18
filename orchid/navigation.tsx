import { ThemeSwitch } from "./ThemeSwitch";
import { useLayoutEffect, useState } from "react";
import { createRoot } from "react-dom/client";
import "./navigation.css";

type Destination = Readonly<{ label: string; href: string; current: boolean }>;
type Section = Readonly<{ name: string; links: readonly Destination[] }>;

// Import only links already rendered by the server for the current request.
function readMenu(source: HTMLElement): Section[] {
  return Array.from(source.querySelectorAll(":scope > details"), group => {
    const name = group.querySelector("summary")?.textContent?.trim();
    const links = Array.from(group.querySelectorAll("a[href]"), anchor => {
      const label = anchor.textContent?.trim();
      const url = new URL(anchor.getAttribute("href")!, document.baseURI);
      if (!label || url.origin !== location.origin || !/^https?:$/.test(url.protocol))
        throw new Error("Invalid navigation destination");
      return { label, href: url.href, current: anchor.getAttribute("aria-current") === "page" };
    });
    if (!name || !links.length) throw new Error("Incomplete navigation");
    return { name, links };
  });
}

function Navigation({ source, sections }: { source: HTMLElement; sections: Section[] }) {
  const [term, setTerm] = useState("");
  const query = term.trim().toLowerCase();
  const visible = sections.map(section => ({
    ...section,
    links: section.links.filter(link =>
      (section.name + " " + link.label).toLowerCase().includes(query))
  })).filter(section => section.links.length);

  useLayoutEffect(() => {
    source.hidden = true;
    return () => { source.hidden = false; };
  }, [source]);

  return <div className="orchid-menu">
    <strong>KEEPER</strong>
    <input type="search" aria-label="Filter navigation" placeholder="Find a page"
      value={term} onChange={event => setTerm(event.target.value)} />
    {visible.length === 0 && <p role="status">No matching pages</p>}
    {visible.map(section => <details key={section.name}
      open={!!query || section.links.some(link => link.current) || section.name === "+ New reservation"}>
      <summary>{section.name}</summary>
      {section.links.map(link => <a key={link.href} href={link.href}
        aria-current={link.current ? "page" : undefined}>{link.label}</a>)}
    </details>)}
    <button type="button" onClick={() => {
      source.hidden = false;
      source.querySelector("summary")?.focus();
      source.nextElementSibling?.setAttribute("hidden", "");
    }}>Use classic menu</button>
  </div>;
}

for (const host of document.querySelectorAll<HTMLElement>("[data-orchid-navigation]")) {
  const source = host.previousElementSibling;
  if (!(source instanceof HTMLElement) || !source.matches(".keeper-menu")) continue;
  try {
    const sections = readMenu(source);
    if (sections.length) createRoot(host, {
      onUncaughtError: () => { source.hidden = false; host.hidden = true; }
    }).render(<Navigation source={source} sections={sections} />);
  } catch {
    source.hidden = false;
    console.warn("Orchid navigation unavailable. Using classic links.");
  }
}

const themeHost = document.querySelector("[data-orchid-theme]");
if (themeHost) createRoot(themeHost).render(<ThemeSwitch />);
