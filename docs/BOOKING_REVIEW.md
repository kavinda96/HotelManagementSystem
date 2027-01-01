# Booking review against 53428df

## Scope and acceptance criteria

Keep the existing checkout, capacity, pricing, inventory and payment rules. Remove unused code only. No schema changes or production data access. Before release, require a clean build, the full Windows LocalDB suite including race and hotel isolation cases, finance checks and database-backed browser flows.

## Follow-up cases

1. **Daily inventory after early checkout.** ReservationBookingGuard.OverlappingRooms releases checked-out rooms. RoomPlan shortens calendar bars using RealCheckOutDate. ManagementReports builds the daily inventory from assignment dates and treats valid non-booked stays as sold. A scheduled three-night stay checked out after one night can therefore still consume two nights in reports. Another reservation for the same room and night can be classified as stayed instead of reserved because the report combines entries with Boolean OR. Reproduce with one room, early checkout and a second booking. Compare the calendar and daily report for each night, including a split assignment. Define how same-day use should count separately from overnight occupancy. Preserve agreed charges and original dates.
2. **Automatic mail after commit.** SecurityAudit.Publish calls MailQueue.Committed. TryAdd catches enqueue failures and returns false, which Committed ignores. Worker retries cannot recover a notification that never entered the queue. Distinguish disabled, duplicate and failed jobs. Record a durable event with the business transaction and retry delivery by event identity. Test failed insertion, service restart and duplicate delivery without repeating a booking or payment. Direct mail uses a separate path.
3. **Split search at larger properties.** SmartAllocation.Rank stores qualifying ordered room pairs before sorting and taking ten per group. With 100 eligible rooms free throughout, mixed types permitted and sufficient nights, this can materialize 9,900 split options. Benchmark before changing ranking. Compare a bounded implementation against the current ordering for ties, fixed move dates and category filters.
4. **Audit retention.** SecurityAudit.Record appends to SQL with a daily file fallback. Confirm the live retention, backup, alerting and recovery arrangements separately. Keep financial and owner recovery history intact. No purge is part of this review.
5. **Search latency.** DeskSearchTests.BenchmarkInteractiveAndBoundedSearch missed the one-second limit for the 19th fastest of 20 searches during a concurrent browser run. Repeat on dedicated hardware before changing the time budget. This benchmark exercises DeskSearch, separate from SmartAllocation.

## Cleanup boundaries

Removed the unused invoice generator registration and implementation, simulated in-memory billing writes, unused lookup methods, commented filter template and its model, and an unused registration field. The active bill query still uses the scoped context and its existing transaction-status filter. Existing invoice assignments, database columns and migration history remain in place.
