# Internal presentation review

Keep this document outside the published artifact. Evidence consists of the public homepage HTML and linked product and pricing pages retrieved during this review. The observations describe public positioning. No competitor software was tested. Image, responsive and motion observations are based on markup, navigation and media cues. Interaction smoothness, measured mobile performance, support quality and conversions were not independently verified.

## Availability

The [Version 5 homepage](https://keeper-hotel-draft.buffmacaw4096.chatgpt.site/), [feature directory](https://keeper-hotel-draft.buffmacaw4096.chatgpt.site/features.html) and [guides](https://keeper-hotel-draft.buffmacaw4096.chatgpt.site/guides.html) returned HTTP 401. The same homepage supplies #experience, #websites, #numbers and #pricing. Those sections could not be inspected. The proxy rejected the HTTPS tunnel to [keeper.lk](https://keeper.lk) with 403. This does not establish that the site is down. No conclusions about omissions or design quality of the existing draft are inferred. Coverage below describes this implementation.

## Evidence and design choices

|Source|Home, navigation, depth and visual communication|Pricing and conversion|Trust, education, mobile and search signals|
|---|---|---|---|
|[KOMO](https://komo.lk) · [hotel](https://komo.lk/hotel/) · [booking engine](https://komo.lk/hotel/booking-engine/)|Product selection separates hotel, POS and payroll. Hotel detail shows arrival and folio examples, audit history and restaurant billing. Room-based illustrations make the operations concrete.|Calculator, hotel plan examples, demo and onboarding for web booking on qualifying plans. A separate channel manager path is visible.|Client and founder content, support and FAQ copy. Viewport, canonical, structured data and animation markers. Check the local hotel story before expanding into unrelated modules.|
|[Cloudbeds](https://www.cloudbeds.com) · [plans](https://www.cloudbeds.com/pricing/) · [engine](https://www.cloudbeds.com/booking-engine/)|High-level growth message, product paths into websites, direct booking and revenue. Carousel markup and media support a broad platform story. Property-size segmentation appears in FAQs.|Named tiers, add-ons and demo prompts. The booking page emphasises mobile conversion and measurement.|Testimonials, help centre, FAQ and enterprise material. Responsive styles and structured data. Use a shorter path to a concrete task for an independent operator.|
|[Mews](https://www.mews.com) · [plans](https://www.mews.com/en/pricing) · [engine](https://www.mews.com/en/products/booking-engine)|Platform, solutions and resources taxonomy. Prominent outcome headlines lead to PMS, F&B, payments and revenue products. Responsive pictures and swiper elements accompany product stories.|Tailored quote, demo, plan comparison and named packages. Booking page foregrounds direct revenue, extras and sale of spaces.|Customer examples, explanatory FAQs and resource paths. Hamburger and responsive image markup, canonical and structured data. Avoid importing claims about automation or payment processing.|
|[Little Hotelier](https://www.littlehotelier.com) · [plans](https://www.littlehotelier.com/pricing/) · [engine](https://www.littlehotelier.com/hotel-booking-engine/)|Identifies small properties immediately. Booking channels, website builder and engine have distinct paths. Video and carousels support product and customer stories.|Plan selector, demo viewing and direct booking offers, extras and packages.|Help centre, support and owner testimonials. Responsive breakpoints and search metadata. Preserve the audience clarity while showing the actual division between website and integration services.|
|[SiteMinder](https://www.siteminder.com) · [plans](https://www.siteminder.com/pricing/) · [engine](https://www.siteminder.com/hotel-booking-engine/)|Distribution and revenue proposition. Dashboard-like inventory, pace and status views expose product vocabulary early. Navigation includes direct booking, websites and pricing intelligence. Carousel and swiper markers.|Property and group packages, add-ons and booking engine paths. Group booking story explicitly addresses multi-property discovery.|Partner, customer and award signals. Dedicated mobile menu markup, canonical and schema. Show explainable figures with local examples instead of importing their claims.|

## Decision matrix

|Public reference capability or pattern|KEEPER evidence from AUDIT.md|Current coverage|Recommendation and priority|
|---|---|---|---|
|KOMO hotel arrival and billing views|Calendar and payer split, component checks|Light and dark Orchid dashboard component renders, calendar preview, billing toggle|P0 verify against signed-in captures on the scoped Windows fixture|
|KOMO direct web booking and channel manager|Staff-reviewed direct requests gated, manual channel reminders|Website comparison, API, FAQ|P0 test actual property onboarding and explain calendar update responsibilities|
|KOMO calculator and Little Hotelier plan selection|No approved rate card|Local enquiry planner|P0 verify contact destination, retention, abuse controls and commercial terms before delivery|
|Cloudbeds websites and engine conversion|Two themes, controlled publish, requests and conversion reporting|Theme captures, booking API and reports|P0 verify staged request lifecycle and host isolation|
|Mews connected workflows|Folio, tender recording, expense and stock logic|Billing, finance and stock demos|P1 add signed-off invoice and stock movement captures. Do not imply a payment gateway|
|SiteMinder inventory and pace|Actual booked physical room counts|Seven-night report example, linked inventory|P1 document occupancy reconciliation with early checkout cases|
|Little Hotelier small-property positioning|Linked bedrooms, beds and private rooms|Six property pages and four role tours|P1 collect verified owner field examples and usability feedback|
|International help and education paths|English and partial Sinhala|29 searchable bilingual guides with topic filters|P0 native-language review, P1 add verified screenshots to every guide|
|International proof and trust material|Staff grants, audit records and approvals|About, permissions, time limits, approvals and privacy|P1 obtain permission for case studies. No invented awards, uptime or outcome statistics|
|Responsive menus, animation and SEO across reference set|Independent static output|Sticky menu, labelled examples, reduced motion, canonicals, sitemap|P1 check Safari, real assistive technology and deployed performance|

P0 means verify before public launch. P1 identifies the next improvements. No reference assets, scripts or page copy are included in the site.
