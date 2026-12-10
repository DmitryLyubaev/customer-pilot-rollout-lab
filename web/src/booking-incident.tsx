import { useState, type FormEvent } from "react";
import { dateTime, errorMessage, request } from "./shared";

type BookingKey = { accountId: string; reference: string };
type Booking = BookingKey & {
  status: "Pending" | "Confirmed";
  confirmedAt: string | null;
  activeRevision: number;
};
type Attempt = {
  id: number;
  kind: "Delivery" | "Replay" | "Recovery";
  outcome: "Queued" | "Failed" | "Applied" | "AlreadyApplied";
  errorCode: string | null;
  queuedAt: string;
  completedAt: string | null;
  mappingRevision: number | null;
  traceId: string | null;
};
type PartnerEvent = {
  id: string;
  partnerEventId: string;
  partnerStatus: string;
  receivedAt: string;
  traceId: string | null;
  duplicateCount: number;
  attempts: Attempt[];
};
type Timeline = {
  booking: Booking;
  mappingRevision: number;
  bookedMappingEnabled: boolean;
  confirmationCount: number;
  events: PartnerEvent[];
  mappingHistory: { revision: number; bookedMappingEnabled: boolean; changedAt: string; changedBy: string }[];
};

const juniper = { id: "juniper", name: "Juniper Field Services", reference: "JUN-104" };
const demoAccounts = [juniper, { id: "cedar", name: "Cedar Service Desk", reference: "CED-204" }];
const operator = { "X-Pilot-Role": "operator" };

function bookingPath(booking: BookingKey) {
  return `/${encodeURIComponent(booking.accountId)}/${encodeURIComponent(booking.reference)}`;
}

function useRequestAction() {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  async function run(action: () => Promise<void>) {
    setBusy(true);
    setError("");
    try {
      await action();
    } catch (reason) {
      setError(errorMessage(reason));
    } finally {
      setBusy(false);
    }
  }

  return { busy, error, run, clearError: () => setError("") };
}

function BookingSearch({ action, busy, onEdit, onSearch }: {
  action: string;
  busy: boolean;
  onEdit: () => void;
  onSearch: (booking: BookingKey) => void;
}) {
  const [selected, setSelected] = useState(juniper);
  const [reference, setReference] = useState(juniper.reference);

  function submit(event: FormEvent) {
    event.preventDefault();
    if (!busy && reference.trim()) onSearch({ accountId: selected.id, reference: reference.trim() });
  }

  return <form className="settings booking-search" onSubmit={submit}>
    <label>Account
      <select value={selected.id} disabled={busy} onChange={event => {
        const account = demoAccounts.find(item => item.id === event.target.value);
        if (account) {
          setSelected(account);
          setReference(account.reference);
          onEdit();
        }
      }}>
        {demoAccounts.map(account => <option key={account.id} value={account.id}>{account.name}</option>)}
      </select>
    </label>
    <label>Booking reference
      <input value={reference} disabled={busy} required spellCheck={false} autoComplete="off" onChange={event => {
        setReference(event.target.value);
        onEdit();
      }} />
    </label>
    <button type="submit" className="primary" disabled={busy || !reference.trim()}>{action}</button>
  </form>;
}

function UtcTime({ value }: { value: string | null }) {
  return value ? <time dateTime={value}>{dateTime.format(new Date(value))} UTC</time> : <>-</>;
}

export function BookingStatusView() {
  const [booking, setBooking] = useState<Booking>();
  const { busy, error, run, clearError } = useRequestAction();

  return <main className="workspace">
    <div className="panel lookup-panel">
      <BookingSearch action="Check booking status" busy={busy} onEdit={() => {
        setBooking(undefined);
        clearError();
      }} onSearch={key => void run(async () => {
        setBooking(await request<Booking>(`/api/bookings${bookingPath(key)}`));
      })} />
      {error && <p className="feedback text-bad" role="alert">{error}</p>}
      {booking && <section className="booking-result" aria-labelledby="booking-title">
        <div className="panel-heading">
          <h2 id="booking-title">Booking {booking.reference}</h2>
          <span className={`status ${booking.status === "Confirmed" ? "good" : ""}`} role="status">{booking.status}</span>
        </div>
        {booking.confirmedAt && <p className="feedback">Confirmed <UtcTime value={booking.confirmedAt} /></p>}
      </section>}
    </div>
  </main>;
}

function mappingLabel(enabled: boolean) {
  return enabled ? "BOOKED mapped" : "BOOKED unmapped";
}

function EventCard({ event, canReplay, onReplay }: { event: PartnerEvent; canReplay: boolean; onReplay: () => void }) {
  return <article className="event-card" aria-labelledby={`event-${event.id}`}>
    <div className="panel-heading event-heading">
      <h3 id={`event-${event.id}`}>{event.partnerEventId}</h3>
      <button disabled={!canReplay} onClick={onReplay}>Replay original event</button>
    </div>
    <dl className="incident-details">
      <div><dt>Event ID</dt><dd><code>{event.id}</code></dd></div>
      <div><dt>Partner status</dt><dd>{event.partnerStatus}</dd></div>
      <div><dt>Received</dt><dd><UtcTime value={event.receivedAt} /></dd></div>
      <div><dt>Callback trace ID</dt><dd><code>{event.traceId ?? "-"}</code></dd></div>
      <div><dt>Duplicate deliveries</dt><dd>{event.duplicateCount}</dd></div>
    </dl>
    <div className="table-wrap"><table aria-label="Processing attempts">
      <thead><tr>
        <th scope="col">Attempt</th><th scope="col">Outcome</th><th scope="col">Mapping revision</th>
        <th scope="col">Queued</th><th scope="col">Completed</th><th scope="col">Attempt trace ID</th>
      </tr></thead>
      <tbody>{event.attempts.map(attempt => <tr key={attempt.id} className={attempt.outcome === "Failed" ? "failed-row" : undefined}>
        <td>{attempt.kind} #{attempt.id}</td>
        <td>
          <span className={attempt.outcome === "Failed" ? "text-bad" : attempt.completedAt ? "text-good" : undefined}>
            {attempt.outcome === "AlreadyApplied" ? "Already applied" : attempt.outcome}
          </span>
          {attempt.errorCode && <code className="small">{attempt.errorCode}</code>}
        </td>
        <td>{attempt.mappingRevision === null ? "-" : `r${attempt.mappingRevision}`}</td>
        <td><UtcTime value={attempt.queuedAt} /></td>
        <td><UtcTime value={attempt.completedAt} /></td>
        <td><code>{attempt.traceId ?? "-"}</code></td>
      </tr>)}</tbody>
    </table></div>
  </article>;
}

export function SupportTimelineView() {
  const [timeline, setTimeline] = useState<Timeline>();
  const [notice, setNotice] = useState("");
  const { busy, error, run, clearError } = useRequestAction();

  async function load(key: BookingKey) {
    setTimeline(await request<Timeline>(`/api/support${bookingPath(key)}`));
  }

  function update(action: () => Promise<string>) {
    if (!timeline) return;
    setNotice("");
    void run(async () => {
      setNotice(await action());
      await load(timeline.booking);
    });
  }

  function simulate(booking: Booking) {
    update(async () => {
      const receipt = await request<{ duplicate: boolean }>("/api/partner/callback", {
        accountId: booking.accountId,
        bookingReference: booking.reference,
        partnerEventId: "DEMO-JUN-104-BOOKED",
        status: "BOOKED",
      });
      return receipt.duplicate ? "Duplicate BOOKED callback recorded." : "BOOKED callback accepted for processing.";
    });
  }

  function fix(booking: Booking) {
    update(async () => {
      const result = await request<{ mappingRevision: number }>(`/api/support${bookingPath(booking)}/mapping`, {}, operator);
      return `BOOKED mapping updated to r${result.mappingRevision}.`;
    });
  }

  function replay(booking: Booking, eventId: string) {
    update(async () => {
      await request(`/api/support${bookingPath(booking)}/events/${encodeURIComponent(eventId)}/replay`, {}, operator);
      return "Replay queued. Refresh the timeline to see the processing outcome.";
    });
  }

  const failedAttempts = timeline?.events.flatMap(event => event.attempts).filter(attempt => attempt.outcome === "Failed") ?? [];
  const hasUnmappedStatus = failedAttempts.some(attempt => attempt.errorCode === "UNMAPPED_STATUS");

  return <main className="workspace">
    <div className="panel">
      <BookingSearch action="Search timeline" busy={busy} onEdit={() => {
        setTimeline(undefined);
        setNotice("");
        clearError();
      }} onSearch={key => {
        setNotice("");
        void run(() => load(key));
      }} />
      {error && <p className="feedback text-bad" role="alert">{error}</p>}
      {timeline && <section className="timeline" aria-labelledby="timeline-title">
        <div className="panel-heading timeline-heading">
          <h2 id="timeline-title">Timeline for {timeline.booking.reference}</h2>
          <button disabled={busy} onClick={() => {
            setNotice("");
            void run(() => load(timeline.booking));
          }}>Refresh timeline</button>
        </div>
        <dl className="incident-details summary-details">
          <div><dt>Booking status</dt><dd><span className={`status ${timeline.booking.status === "Confirmed" ? "good" : ""}`}>
            {timeline.booking.status}
          </span></dd></div>
          <div><dt>Booking rule revision</dt><dd><span className="revision">r{timeline.booking.activeRevision}</span></dd></div>
          <div><dt>Partner mapping r{timeline.mappingRevision}</dt><dd>
            <span className={`status ${timeline.bookedMappingEnabled ? "good" : "bad"}`} data-testid="mapping-state">
              {mappingLabel(timeline.bookedMappingEnabled)}
            </span>
          </dd></div>
          <div><dt>Failed attempts</dt><dd>{failedAttempts.length}</dd></div>
          <div><dt>Callback confirmations</dt><dd data-testid="confirmation-count">{timeline.confirmationCount}</dd></div>
          <div><dt>Confirmed at</dt><dd><UtcTime value={timeline.booking.confirmedAt} /></dd></div>
        </dl>
        <div className="actions">
          {timeline.booking.accountId === juniper.id && timeline.booking.reference === juniper.reference &&
            <button disabled={busy} onClick={() => simulate(timeline.booking)}>Send BOOKED callback</button>}
          {timeline.booking.accountId === juniper.id &&
            <button disabled={busy || timeline.bookedMappingEnabled || !hasUnmappedStatus}
              onClick={() => fix(timeline.booking)}>Fix BOOKED mapping</button>}
        </div>
        {notice && <p className="feedback text-good" role="status">{notice}</p>}

        <div className="timeline-events">
          <h3>Partner events</h3>
          {timeline.events.length ? timeline.events.map(event => <EventCard key={event.id} event={event}
            canReplay={!busy && timeline.bookedMappingEnabled && event.attempts.some(attempt => attempt.kind === "Delivery")
              && event.attempts.some(attempt => attempt.outcome === "Failed")
              && !event.attempts.some(attempt => attempt.outcome === "Queued")}
            onReplay={() => replay(timeline.booking, event.id)} />) : <p className="small">No partner events for this booking.</p>}
        </div>

        <div className="timeline-events">
          <h3>Mapping history</h3>
          <div className="table-wrap"><table aria-label="Mapping history">
            <thead><tr><th scope="col">Revision</th><th scope="col">BOOKED mapping</th><th scope="col">Changed at</th><th scope="col">Changed by</th></tr></thead>
            <tbody>{timeline.mappingHistory.map(change => <tr key={change.revision}>
              <td>r{change.revision}</td><td>{mappingLabel(change.bookedMappingEnabled)}</td>
              <td><UtcTime value={change.changedAt} /></td><td>{change.changedBy}</td>
            </tr>)}</tbody>
          </table></div>
        </div>
      </section>}
    </div>
  </main>;
}
