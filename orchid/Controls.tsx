import { ui } from "./language";
import { useLayoutEffect, useRef, type ReactNode } from "react";
import type { Destination } from "./management";

const icons = {
  overview: "M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z",
  calendar: "M3 5h18v16H3z M3 10h18 M7 3v4 M17 3v4",
  bookings: "M5 3h14v18l-7-4-7 4z M9 8h6 M9 12h6",
  rooms: "M2 4v16 M2 15h20v5 M6 15V9h6v6 M12 8h6q4 0 4 7",
  guests: "M7 7a5 5 0 1 0 10 0a5 5 0 1 0-10 0 M3 22v-2q0-7 9-7t9 7v2",
  more: "M3 6h18 M3 12h18 M3 18h18",
  search: "M17 10a7 7 0 1 0-14 0a7 7 0 1 0 14 0 M15 15l7 7"
};
export type IconName = keyof typeof icons;
export function Icon({ name }: { name: IconName }) {
  return <svg aria-hidden="true" width="22" height="22" viewBox="0 0 24 24"
    fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinejoin="round">
    <path d={icons[name]}/>
  </svg>;
}

export function PageLink({ link, children }: {link: Destination; children?: ReactNode}) {
  return <a href={link.href} aria-current={link.current ? "page" : undefined}>
    {children ?? link.label}
  </a>;
}

export function Drawer({ title, close, children }: {
  title: string; close: () => void; children: ReactNode
}) {
  const ref = useRef<HTMLDialogElement>(null);
  useLayoutEffect(() => {
    const dialog = ref.current!;
    dialog.showModal();
    dialog.querySelector("input")?.focus();
    return () => dialog.close();
  }, []);
  return <dialog ref={ref} className="orchid-drawer" aria-label={title} onCancel={close}>
    <div className="orchid-heading">
      <h2>{ui(title)}</h2><button type="button" aria-label={ui("Close")} onClick={close}>×</button>
    </div>
    {children}
  </dialog>;
}
