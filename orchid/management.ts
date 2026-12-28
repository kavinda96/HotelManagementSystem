/** Version 1, rendered in the authenticated document. No cross-request cache. */
export type Destination = Readonly<{
  label: string;
  href: string;
  page: string;
  filter: string;
  current: boolean;
}>;
export type Section = Readonly<{ name: string; links: readonly Destination[] }>;
export type Workspace = Readonly<{
  route: string;
  sections: readonly Section[];
  booking?: Section;
}>;

export function readWorkspace(host: HTMLElement, source: HTMLElement): Workspace {
  const route = host.dataset.route;
  if (host.dataset.orchidShell !== "1" || !route?.startsWith("/"))
    throw new Error("Unsupported shell version");

  const sections: Section[] = [];
  let booking: Section | undefined;
  for (const group of source.querySelectorAll(":scope > details")) {
    const name = group.getAttribute("data-section") || group.querySelector("summary")?.textContent?.trim();
    const links = Array.from(group.querySelectorAll<HTMLAnchorElement>("a"), anchor => {
      const label = anchor.textContent?.trim();
      const raw = anchor.getAttribute("href");
      if (!label || !raw) throw new Error("Incomplete destination");
      const url = new URL(raw, document.baseURI);
      if (url.origin !== location.origin || !/^https?:$/.test(url.protocol) || url.username || url.password)
        throw new Error("Invalid destination");
      return { label, href: url.href, current: anchor.getAttribute("aria-current") === "page",
        page: anchor.dataset.page ?? "", filter: anchor.dataset.filter ?? "" };
    });
    if (!name || !links.length) throw new Error("Incomplete section");
    if (group.matches(".keeper-new")) booking = { name, links };
    else sections.push({ name, links });
  }
  if (!sections.length) throw new Error("No staff destinations");
  return { route, sections, booking };
}
