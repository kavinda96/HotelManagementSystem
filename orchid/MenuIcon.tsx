const paths: Record<string,string> = {
  Workspace: "M3 3h7v10H3zM14 3h7v6h-7zM3 17h7v4H3zM14 13h7v8h-7z",
  "Front desk": "M2 19h20M3 16a9 9 0 0 1 18 0ZM12 7V4m-2 0h4M7 13q1-2 3-2",
  Reservations: "M5 5h14q2 0 2 2v12q0 2-2 2H5q-2 0-2-2V7q0-2 2-2ZM7 3v4m10-4v4M3 10h18M9 15l2 2 4-4",
  Guests: "M13 8a4 4 0 1 1-8 0 4 4 0 0 1 8 0ZM2 20q0-5 7-5t7 5M16 4a4 4 0 0 1 0 8m2 3q4 1 4 5",
  Housekeeping: "M9 3q1 8 7 9-6 1-7 9-1-8-7-9 6-1 7-9ZM18 2v6m-3-3h6m-2 11v5m-2.5-2.5h5",
  "Rates & pricing": "M3 4h9l9 9-8 8-10-10ZM8 8a1 1 0 1 0 0 .01Z",
  "Sales & partners": "M10 14a5 5 0 0 0 7 0l3-3a5 5 0 0 0-7-7l-2 2M14 10a5 5 0 0 0-7 0l-3 3a5 5 0 0 0 7 7l2-2",
  "Food & beverage": "M4 3v6q0 3 3 3t3-3V3M7 3v18M19 21V3q-5 3-5 11h5",
  Finance: "M20 8H5a2 2 0 0 1 0-4h12v4M3 6v12q0 2 2 2h15V8m0 4h-5v4h5",
  Reports: "M3 3v18h18M7 17v-5m6 5V5m6 12V9",
  Accommodation: "M3 20V9q0-2 2-2h14q2 0 2 2v11M3 17h18M3 13h18M7 13v-3h10v3m-5-3v3",
  Administration: "M12 2 3 6v5q0 7 9 11 9-4 9-11V6ZM8 12l3 3 5-6",
  Settings: "M3 6h4m4 0h10M3 12h11m4 0h3M3 18h5m4 0h9M7 4h4v4H7zM14 10h4v4h-4zM8 16h4v4H8z",
  "Quick actions": "M14 2 4 14h7l-1 8 10-12h-7Z",
  Favourites: "M12 2.8 15 9l6.8 1-4.9 4.8 1.2 6.7-6.1-3.2-6.1 3.2 1.2-6.7L2.2 10 9 9Z",
  Recent: "M3 10a9 9 0 1 1 1 7M3 5v5h5m4-3v5l4 2"
};

export function MenuIcon({name}: {name:string}) {
  return <svg aria-hidden="true" width="20" height="20" viewBox="0 0 24 24"
    fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
    <path d={paths[name] ?? paths.Workspace}/>
  </svg>;
}
