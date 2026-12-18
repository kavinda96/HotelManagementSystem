# Phase 09A • Calendar navigation pilot

Approved visual direction [Orchid V3](https://chatgpt.com/space/page_ba5c92cac1408191aceab7fffb76aae6). First increment only. No booking, financial, session or database changes. G08 and G09 remain separate release decisions.

Build before starting or publishing the Razor project. From orchid run `npm ci` then `npm run build` with Node 22 and npm 11. Output in RazorPagesMovie/wwwroot/orchid is generated and ignored. No CDN or runtime Node service. Keep bundled licence comments.

In isolated development set `Orchid__CalendarNavigation=true` for the app process. Sign in with verified property membership and open /Calender/CalenderView. Default off. Unset and restart to roll back. Use classic menu restores the original menu for that viewport until reload. Header, hold reminders, logout and route content remain Razor.

The management contract is the request's rendered menu. Read section summaries and anchor text, same-origin URLs including filters and current page. Never infer grants, tenant identifiers or prices. No persistent state. Both navigation instances use the same component. No React mutation endpoints.

## Acceptance before expanding

- Compare all links and query parameters to classic navigation with desk and manager roles on two properties. Test denied deep links, expired sessions, membership revocation and property switching on disposable fixtures.
- At 390 and 1440 pixels verify keyboard filtering, focus, current destination, booking choices and fallback with assets blocked. Verify existing active hold actions, breadcrumb and session warning.
- Run solution build, separate test project and scoped browser suite. Keep production flag off. Remaining 09A work includes route inventory, full shell, themes, component library, management contracts and integration coverage.

## Shell preferences

The header switch follows system colour preference until changed. Only the dark-mode boolean is stored. Razor owns the property name, session and hold links. Calendar content retains its original colours. After building, run `python orchid/check_shell.py` from the repository root with Python Playwright and Chromium installed. Optionally set CHROMIUM_PATH to a Chromium executable. This test intercepts network requests and exercises the bundle against fixture markup, independently of the authenticated integration suite.
