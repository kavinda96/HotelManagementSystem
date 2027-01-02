# KEEPER marketing

This directory builds independently of the operational solution. All routes are static HTML. The optional screenshot refresh tools use non-production component sources. No credentials, database, public booking service, cookies, analytics or server runtime are needed by the published site.

## Run and review

Use Node 24 and npm from a clean checkout.

```sh
cd marketing
npm ci
npm run dev
```

Visit http://localhost:3000/. Edit files under src or public and rerun `npm run build` to refresh the output. The small HTTP server serves dist for local review only. In another terminal in marketing run the following.

```sh
npm test
npx playwright install chromium
npm run qa
node tests/motion.js
CHROME_PATH=/usr/bin/chromium bash tests/lighthouse.sh
```

For an installed Chromium set CHROMIUM_PATH for Playwright instead of installing its browser and set CHROME_PATH to the actual path for Lighthouse. Use the Lighthouse script only against the local build in a disposable development environment. It launches headless Chromium without its sandbox. The QA script expects port 3000. It writes desktop and mobile captures in results/shots and the six home widths. Results and generated output stay out of Git. Run tests/social.js via Node against the local build to refresh the social image, inspect it and rebuild. See [checks and limitations](docs/QA.md).

The build produces 44 indexable pages and a 404. Start with the following paths for a product review.

|Path|What to check|
|---|---|
|/features/intelligent-room-suggestions/|Change the family, select Nearby and compare a manual combination.|
|/features/housekeeping/|Find a bed, service room 103, switch to the supervisor and then to reception to complete the transfer.|
|/solutions/housekeeping/|Follow four staff workflows. Check that Request a demo passes those topics into the planner.|
|/features/group-bookings/|Confirm one place in a wedding block, then release unused rooms.|
|/demo/#voucher|Try a duplicate reference and compare the required review with the successful example.|
|/demo/#finance|Compare cash and profit for two illustrative months.|
|/help/|Filter 29 English and Sinhala guides by topic, then search within the results.|

## Design and information architecture

The front page answers what the product does, shows the Orchid dashboard with sample data in light and dark modes, links to an interactive calendar illustration through Try calendar and offers a demo request or a self-guided tour. Product groups 22 features by front desk, hotel operations and business management under /features/. Six property pages and four team tours under /solutions/ connect visitors to relevant examples. The four roles are owners, receptionists, accountants and housekeeping teams. /demo/ groups the interactive examples, /hotel-websites/ explains the managed option and /booking-api/ serves existing-site owners. Both lead to /pricing/ with an explicit option. /contact/ and /request-demo/ reuse the enquiry planner. /resources/ leads to /help/ and education. /about/ covers access controls and /privacy/ explains local data handling.

- src/build.js renders the common shell, pages, metadata and sitemap. public/app.js progressively enhances navigation, the gallery, the planner and language filtering. public/demos.js renders the same initial example at build time and handles deterministic states in the browser. public/allocation.js and public/operations.js implement the family, housekeeping, voucher, split and villa examples with isolated state. The public site does not run staff code or access hotel data.
- src/content.js owns feature, solution and demo content. src/guides.js pairs English and Sinhala articles. Have a native hospitality reviewer approve each Sinhala translation. Menus, main pages and example controls are English. When adding translated routes, generate language-specific canonicals, reciprocal hreflang links and lang attributes. The current help page switches language inline.
- src/pricing.js holds optional offer metadata in minor units. The list is deliberately empty. Do not add unapproved rates. The planner carries feature and website selections into a text or unaddressed email draft locally and has browser constraints, a hidden trap and repeat guard. The submit control requires JavaScript and CSP disallows form navigation. Nothing is sent or persisted by KEEPER. Before enabling delivery, verify the recipient, lawful handling, retention, notices, server validation, rate limits, spam challenge, duplicate protection, failure states and a test inbox on a separate enquiry service. Frontend checks are not security controls.
- public/site.css and public/tour.css define forest ink #112f2b, deep green #075748, mint #e3f3ec, warm gold #ffd386 and off-white #f6f8f6. The K symbol uses angular negative space. DM Sans handles labels and figures, Instrument Serif italic highlights the hero, Noto Sans Sinhala extends language coverage. Licences ship with the build. The 1240px content measure, 16–24px surface radii, 8px spacing increments, sticky navigation, clear focus outlines and reduced-motion overrides apply across templates. Lucide paths render inline. The four original illustrative hospitality images were generated for this project. They do not depict customers or verified properties.
- [Evidence and capability matrix](docs/AUDIT.md) and [competitor notes](docs/REFERENCES.md) stay outside dist. [Screenshot provenance](docs/CAPTURES.md) describes what can be refreshed without SQL.

## Hosting recommendation

Use a dedicated Azure Static Web Apps resource for the marketing artifact. A small static generator avoids a second application service, server rendering, database access and client framework hydration. A free tier can suit internal evaluation if current quotas and terms fit. Evaluate Standard for a commercial site needing support or SLA. Check region and current Azure pricing before purchase. An initial footprint is about 4.33 MiB across 96 files, no functions, no dedicated compute, and roughly 0.3–1 MiB per initial home visit depending on viewport and scroll. At 10,000 visits estimate 3–10 GiB transfer before cache effects. Recalculate from deployed logs. No estimate includes the hotel application or public booking workloads.

1. In isolated CI with Node 24, use marketing as working directory. Run npm ci, npm test and the QA suite with a temporary local server. Publish only a freshly generated marketing/dist artifact including staticwebapp.config.json. Keep test outputs and competitor notes private. Use immutable versioned artifacts for rollback.
2. Check TLS, real cache and compression headers, redirects, CSP, valid 404 responses, static asset MIME types, canonical trailing slashes and deep links on an access-restricted, non-indexed staging origin. Confirm robots and sitemap reference https://keeper.lk. Use short HTML caching and validation for assets with stable names. Add fingerprinting before long immutable caching.
3. Only with approval, map keeper.lk and redirect www to the canonical origin, preserving path and query. Reserve these names outside tenant resolution. Do not claim or wildcard hotel hosts. Verify any future {hotel}.keeper.lk staff mapping against approved tenant routing separately. No customer guest domain belongs on this resource.
4. Keep the proposed staff App Service and Azure SQL posture in ../docs/PHASE_16.md, operator-only provisioning in PHASE_17_OWNER.md and separately verified public hotel hosts in WEBSITE_DOMAIN_SETUP.md independent. No shared sessions, identities, API secrets or hotel data endpoints. The repository describes architecture and pilots, not a verified inventory of live Azure resources.
5. Before public launch close the gates in docs/QA.md. No workflow, deployment, Azure configuration, production domain or DNS changes are included.
