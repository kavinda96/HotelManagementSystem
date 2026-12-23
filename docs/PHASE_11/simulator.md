# Phase 11.1 · Local rehearsal

Start-BlueSky.cmd uses the already migrated HotelBlueSkyDev LocalDB. Stop other copies first. Use a test installation only. Requests, holds, audit entries, confirmations and payments are durable and affect local reports and availability. No new migration. Close the process to remove its environment settings.

Sign in on localhost with direct.review and direct.policy. Under Property settings → Online bookings save Request to book, a valid reservations contact and an available currency. Enable direct requests only on this local test hotel. Leave email verification off. Automatic delivery can stay off. Open Booking simulator. Choose a room with published website prices. Enter occupancy per room. Check availability and request a booking. The two sample messages should appear in Email previews.

Review as staff opens another tab. Propose new dates there, refresh the guest tab, compare and accept. Staff must refresh before confirming. Check for one linked unpaid stay and a confirmation preview. Try a different journey for decline or advance verification. Use only simulated funds in a disposable hotel. Start another test forgets the browser key, leaving records and existing holds intact. Decline or cancel pending requests first. Restore policy settings before restarting normally.

The simulator invokes DirectDesk.Public with the same commands under the same lock. It does not exercise the separate HTTP host, Turnstile, SQL transport or SMTP. The browser holds one eight-hour HttpOnly journey cookie scoped to BookingRequests. Its digest includes user, hotel and tenant. Simulation records cannot be retrieved via ordinary public commands. Preview events use the same letter body and HTML renderer, regardless of automatic notification switches. They never enqueue delivery. Live email, public dispatcher, non-loopback requests and production mode disable this tool. A local simulation cannot be used to test email ownership codes.

### One local launch

Run `.\Start-BlueSky.cmd` from PowerShell. Sign in at https://localhost:7218/Homepage. The previous HTTP address on port 5299 redirects to HTTPS. Use the Customer booking page link in Booking requests or https://localhost:7218/BookingRequests?customer=true. Local access still requires review and policy permissions. The public dispatcher stays disabled. The booking email switch can deliver real messages, so use an inbox you control. Night audit defaults to enabled. The legacy simulator shortcut calls the same launcher while keeping opening of new books disabled.
