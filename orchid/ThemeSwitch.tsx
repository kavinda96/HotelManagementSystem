import { ui } from "./language";
import { useLayoutEffect, useState } from "react";

const key = "keeper.shell.dark";

function initialTheme() {
  try {
    const saved = localStorage.getItem(key);
    if (saved !== null) return saved === "true";
  } catch {
    // Storage is optional in private browsing.
  }
  return window.matchMedia("(prefers-color-scheme: dark)").matches;
}

export function ThemeSwitch() {
  const [dark, setDark] = useState(initialTheme);
  useLayoutEffect(() => {
    document.body.dataset.orchid = dark ? "dark" : "light";
    return () => { delete document.body.dataset.orchid; };
  }, [dark]);

  function toggle() {
    setDark(!dark);
    try {
      localStorage.setItem(key, String(!dark));
    } catch {
      // Continue with a page-local preference.
    }
  }

  return <button type="button" className="orchid-theme" onClick={toggle}
    aria-label={ui("Dark navigation theme")} aria-pressed={dark}
    title={ui(dark ? "Use light navigation" : "Use dark navigation")}>
    <svg aria-hidden="true" width="21" height="21" viewBox="0 0 24 24"
      fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round">
      {dark ? <>
        <circle cx="12" cy="12" r="4"/>
        <path d="M12 2v2m0 16v2M2 12h2m16 0h2M5 5l1 1m12 12 1 1M5 19l1-1M18 6l1-1"/>
      </> : <path d="M10 3a9.2 9.2 0 1 0 11 11A9 9 0 0 1 10 3Z"/>}
    </svg>
  </button>;
}
