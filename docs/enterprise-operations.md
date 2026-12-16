# Kestrel operations desk

Open **Operations** in the enterprise rehearsal and select one unit. This view uses a synthetic partner persona with operator permissions for that unit. Use a case's **Investigate** button to carry its reference into support.

Backlog counts imported cases without a receipt for the current revision. Pending age is measured from the first import on the simulated unit clock. Older imported records with no intake timestamp use their recorded due time. Receipt verification shows verified operations divided by committed operations. A lost response is unresolved until a lookup returns that exact receipt. No recorded receipt gives no verification sample. Freshness is the age of the latest recorded import, receipt or verified lookup.

Service objectives use the selected unit clock and an inclusive trailing window for committed receipts. The receipt numerator is the number verified by a normal reply or a successful exact lookup. Backlog uses the oldest pending age across imported cases and has no data until the first import. Equality meets the target. A recorded first breach starts the duration, a subsequent check can confirm a sustained breach, and a healthy check clears it. These targets are proposals for the synthetic rehearsal.

The synthetic normal period records eight attempts, all verified, with a two-minute p95. The incident exercises supply aggregate observations. Fewer than five attempts suppress new alerts. A delay over twice the normal p95 with failed verification is a slow partner. Arrivals above twice the baseline volume with normal processing indicate a demand burst. Absent exporter evidence is a separate signal. Repeating an active signal retains one notification.
