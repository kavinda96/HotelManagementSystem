# ADR 0010 · Commercial accommodation lines

Approved design · D1 foundation

Keep one reservation, the existing booking customer and one scoped commercial identity. Separate room assignments, anonymous party and accepted contracts. An independently sold accommodation line owns its interval. One villa can have multiple assignments. A room move retains line identity. A replacement commercial sale may introduce a new identity. Sold product and booked type remain distinct from assignment. Keep product component membership and prior revisions immutable. Never copy customer PII to guess who stayed.

Use an additive SQL-owned history schema with scoped composite keys and immutable-by-application revision inserts in the same transaction as StayBook. SQL-only migration objects require explicit future migrations and use Database.Migrate. EnsureCreated does not install them. The existing JSON contains detailed original financial terms. Retain it for reconciliation. Old records receive only a scoped header until evidence establishes the contract. No second reservation, posting or inventory engine. Snapshot storage grows with amendments, so measure growth at D7.
