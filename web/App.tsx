import { useEffect, useRef, useState, type ReactNode } from 'react';
import {
  Activity, ArrowDownToLine, ArrowLeft, ArrowRight, ArrowUpRight, Check, ChevronRight, CircleHelp, ClipboardCheck,
  Clock3, FileBox, FileImage, FileText, FlaskConical, FolderOpen, History, LayoutDashboard, Menu,
  Plus, RefreshCw, Search, ShieldCheck, UploadCloud, UsersRound, X,
} from 'lucide-react';
import { api, displayDate, isOpen, message, requestOcr, type Patient, type Status, type Summary, type Workspace } from './api';
import { Review } from './Review';

type View = 'overview' | 'inbox' | 'patients' | 'exchange' | 'activity';
const links = [
  { id: 'overview', title: 'Overview', icon: LayoutDashboard },
  { id: 'inbox', title: 'Report inbox', icon: FileText },
  { id: 'patients', title: 'Patient timeline', icon: UsersRound },
  { id: 'exchange', title: 'HMIS exchange', icon: ArrowDownToLine },
  { id: 'activity', title: 'Activity log', icon: History },
] as const;
const statuses: Record<Status, string> = {
  needs_review: 'Needs review', extraction_failed: 'OCR unavailable', approved: 'Approved', rejected: 'Rejected',
};
const samples = [
  { id: 'clear', name: 'Northstar CBC', desc: 'Clean scan · Aanya Rao', icon: FileText },
  { id: 'alternate', name: 'Riverbend CBC', desc: 'Alternate layout · Dev Mehta', icon: FileText },
  { id: 'obscured', name: 'Obscured CBC', desc: 'Missing value · Aanya Rao', icon: FileImage },
  { id: 'thyroid', name: 'Thyroid panel', desc: 'TSH, Free T4 and Free T3 · Isha Nair', icon: FileText },
  { id: 'lipid', name: 'Lipid panel', desc: 'Cholesterol and triglycerides · Kabir Shah', icon: FileText },
  { id: 'glucose', name: 'Glucose and HbA1c', desc: 'Fasting glucose and HbA1c · Meera Sen', icon: FileText },
];
const empty: Workspace = { patients: [], tests: [], reports: [], panels: [], catalogRows: 0, unlabeledRows: 0, hmisDemoEnabled: false };

function route() {
  const parts = location.hash.slice(1).split('/');
  const view = links.some(item => item.id === parts[0]) ? parts[0] as View : 'overview';
  return { view, reportId: parts[0] === 'report' ? parts[1] : undefined };
}
const reportLink = (id: string) => '#report/' + id;

export function Badge({ status }: { status: Status }) {
  return <span className={'badge ' + status}><span className="dot" />{statuses[status]}</span>;
}

export function Dialog({ title, close, children }: { title: string; close: () => void; children: ReactNode }) {
  const element = useRef<HTMLDialogElement>(null);
  useEffect(() => { element.current?.showModal(); }, []);
  return <dialog ref={element} onCancel={event => { event.preventDefault(); close(); }}>
    <div className="dialog-head"><h2>{title}</h2><button className="icon-button" type="button" onClick={close} aria-label="Close"><X size={20} /></button></div>
    {children}
  </dialog>;
}

export function App() {
  const [page, setPage] = useState(route);
  const [data, setData] = useState<Workspace>(empty);
  const [ready, setReady] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [busySample, setBusySample] = useState('');
  const [upload, setUpload] = useState(false);
  const [reset, setReset] = useState(false);
  const [menu, setMenu] = useState(false);
  const [filter, setFilter] = useState('all');

  async function refresh() { setData(await api<Workspace>('/workspace')); }
  async function start() {
    setError('');
    try {
      await api('/session', { method: 'POST' });
      await refresh();
      setReady(true);
    } catch (err) { setError(message(err)); }
  }
  useEffect(() => { void start(); }, []);
  useEffect(() => {
    const change = () => { setPage(route()); setMenu(false); window.scrollTo(0, 0); };
    window.addEventListener('hashchange', change);
    return () => window.removeEventListener('hashchange', change);
  }, []);
  useEffect(() => {
    if (!data.hmisDemoEnabled || page.view !== 'exchange' || page.reportId) return;
    const update = () => void api<Workspace>('/workspace').then(setData).catch(() => {});
    update();
    window.addEventListener('focus', update);
    return () => window.removeEventListener('focus', update);
  }, [data.hmisDemoEnabled, page.view, page.reportId]);

  async function create(path: string, body?: FormData) {
    const response = await requestOcr<{ report: { id: string }; existing: boolean }>(path, { method: 'POST', body });
    setNotice(response.existing ? 'Opened the existing copy of this image.' : 'Report added to the inbox.');
    location.hash = reportLink(response.report.id);
    try { await refresh(); } catch (err) { setError(message(err)); }
  }

  async function loadSample(id: string) {
    setBusySample(id);
    setError('');
    setNotice('');
    try { await create('/samples/' + id); }
    catch (err) { setError(message(err)); }
    finally { setBusySample(''); }
  }

  const active = page.reportId ? 'inbox' : page.view;
  const title = page.reportId ? 'Report review' : links.find(item => item.id === active)!.title;
  const patientName = (id: string) => data.patients.find(patient => patient.id === id)?.name ?? id;

  return <div className="app-shell">
    {menu && <button className="mobile-shade" aria-label="Close navigation" onClick={() => setMenu(false)} />}
    <aside className={'sidebar' + (menu ? ' open' : '')}>
      <a className="brand" href="#overview" onClick={() => setMenu(false)}>
        <span className="brand-icon"><Activity size={24} /></span>
        <span>ReportRelay<small>Lab report intake</small></span>
      </a>
      <nav aria-label="Workspace">
        {links.map(({ id, title: label, icon: Icon }) => <a key={id} href={'#' + id} aria-current={active === id ? 'page' : undefined}
          onClick={() => { setMenu(false); if (id === 'inbox') setFilter('all'); }}>
          <Icon size={18} />{label}
        </a>)}
      </nav>
      <div className="side-foot">
        <div className="side-sandbox"><ShieldCheck size={19} /><div><strong>Synthetic workspace</strong><small>Use demo information only</small></div></div>
        <button className="reset-button" onClick={() => setReset(true)} disabled={!ready}><RefreshCw size={15} /> Reset workspace</button>
      </div>
    </aside>

    <div className="main-shell">
      <header className="topbar">
        <div className="crumb"><button className="icon-button menu-button" aria-label="Open navigation" onClick={() => setMenu(true)}><Menu size={23} /></button>
          <span>Workspace</span><ChevronRight size={15} /><strong>{title}</strong></div>
        <div className="top-actions"><span className="demo-tag"><span className="dot" />Demo workspace</span>
          <button className="button primary" onClick={() => setUpload(true)} disabled={!ready}><Plus size={18} /> New report</button></div>
      </header>
      <main id="main" className="content">
        {error && <div className="feedback error" role="alert">{error}
          {ready ? <button className="plain" onClick={() => setError('')}>Dismiss</button> : <button className="plain" onClick={start}>Retry</button>}</div>}
        {notice && <div className="feedback success" role="status"><Check size={17} />{notice}
          <button className="icon-button" aria-label="Dismiss notification" onClick={() => setNotice('')}><X size={16} /></button></div>}
        {!ready && !error && <div className="empty"><RefreshCw className="spin" size={25} /><p>Opening your workspace…</p></div>}
        {ready && page.reportId && <Review key={page.reportId} id={page.reportId} workspace={data} refresh={refresh} notice={setNotice} />}
        {ready && !page.reportId && <>
          {page.view === 'overview' && <Overview data={data} busy={busySample} loadSample={loadSample} openUpload={() => setUpload(true)}
            toInbox={status => { setFilter(status); location.hash = '#inbox'; }} />}
          {page.view === 'inbox' && <Inbox data={data} initialFilter={filter} openUpload={() => setUpload(true)} />}
          {page.view === 'patients' && <Timeline data={data} />}
          {page.view === 'exchange' && <Exchange data={data} />}
          {page.view === 'activity' && <><Heading title="Activity log" text="Review upload, transcription, and approval events in this workspace." />
            <section className="card"><EventList events={data.reports.flatMap(report => report.audit.map(event => ({
              ...event, href: reportLink(report.id), subject: patientName(report.patientId)
            }))).sort((a, b) => b.at.localeCompare(a.at))} /></section></>}
        </>}
      </main>
    </div>
    {upload && <UploadDialog data={data} close={() => setUpload(false)} submit={async form => { await create('/reports', form); setUpload(false); }} />}
    {reset && <ResetDialog close={() => setReset(false)} submit={async () => {
      await api('/reports', { method: 'DELETE' });
      setReset(false);
      location.hash = '#overview';
      await refresh();
      setNotice('Demo reports and their source files were removed.');
    }} />}
  </div>;
}

export function Heading({ title, text, action }: { title: string; text: string; action?: ReactNode }) {
  return <div className="page-heading"><div><h1>{title}</h1><p>{text}</p></div>{action}</div>;
}

function Overview({ data, busy, loadSample, openUpload, toInbox }: {
  data: Workspace; busy: string; loadSample: (id: string) => void; openUpload: () => void; toInbox: (status: string) => void;
}) {
  const metrics = [
    { title: 'Reports received', count: data.reports.length, label: 'All reports in this workspace', icon: FileText, tone: 'blue', status: 'all' },
    { title: 'Awaiting review', count: data.reports.filter(r => isOpen(r.status)).length, label: 'Verify against the original', icon: Clock3, tone: 'amber', status: 'open' },
    { title: 'Approved reports', count: data.reports.filter(r => r.status === 'approved').length, label: 'Available to export', icon: ClipboardCheck, tone: 'green', status: 'approved' },
  ];
  return <>
    <Heading title="Lab report intake" text="Turn external lab report photos into verified, searchable patient results."
      action={<a className="button secondary overview-action" href="#inbox">Open report inbox <ArrowRight size={17} /></a>} />
    <div className="metrics">{metrics.map(({ title, count, label, icon: Icon, tone, status }) =>
      <button className="metric card" key={title} onClick={() => toInbox(status)}>
        <span className={'tile-icon ' + tone}><Icon size={20} /></span><ArrowUpRight className="metric-arrow" size={17} />
        <span className="metric-label">{title}</span><strong>{count}</strong><small>{label}</small>
      </button>)}</div>
    <div className="overview-grid">
      <section className="card">
        <div className="card-head"><div><h2>Recent reports</h2><p>Track each report from upload to approval.</p></div>
          {data.reports.length > 0 && <a className="text-link" href="#inbox">View all <ArrowRight size={15} /></a>}</div>
        {data.reports.length > 0 ? <ReportTable reports={data.reports.slice(0, 6)} patients={data.patients} compact /> :
          <div className="empty dashboard-empty"><span className="large-icon"><FolderOpen size={30} /></span><h3>No reports yet</h3>
            <p>Upload a synthetic lab report photo or use a sample to see the review workflow.</p>
            <button className="button secondary" onClick={openUpload}><UploadCloud size={17} /> Upload a photo</button></div>}
      </section>
      <section className="card sample-card">
        <div className="sample-head"><span className="tile-icon green"><FlaskConical size={21} /></span>
          <h2>Start with a sample</h2><p>Try OCR on a synthetic report photo.</p></div>
        <div className="samples">{samples.map(({ id, name, desc, icon: Icon }) =>
          <button key={id} onClick={() => loadSample(id)} disabled={!!busy} className="sample">
            <span className="sample-icon"><Icon size={19} /></span><span><strong>{name}</strong><small>{desc}</small></span>
            {busy === id ? <RefreshCw className="spin" size={16} aria-label="Reading report" /> : <ChevronRight size={17} />}
          </button>)}</div>
      </section>
    </div>
    <section className="workflow-card card" aria-label="Intake workflow">
      <div><span className="tile-icon blue"><UploadCloud size={18} /></span><div><strong>Capture</strong><small>Upload the source photo</small></div></div>
      <ChevronRight size={17} className="workflow-arrow" />
      <div><span className="tile-icon amber"><ClipboardCheck size={18} /></span><div><strong>Verify</strong><small>Check the patient and values</small></div></div>
      <ChevronRight size={17} className="workflow-arrow" />
      <div><span className="tile-icon green"><ArrowDownToLine size={18} /></span><div><strong>Transfer</strong><small>Export approved results</small></div></div>
    </section>
  </>;
}

function ReportTable({ reports, patients, compact = false }: { reports: Summary[]; patients: Patient[]; compact?: boolean }) {
  return <div className="table-scroll"><table className={compact ? 'report-table compact' : 'report-table'}>
    <thead><tr><th>Report / patient</th><th>Status</th>{!compact && <th>Report date</th>}<th>Updated</th><th><span className="sr-only">Open</span></th></tr></thead>
    <tbody>{reports.map(report => <tr key={report.id}>
      <td><a className="file-link" href={reportLink(report.id)}><span className="sample-icon"><FileText size={18} /></span>
        <span><strong>{patients.find(patient => patient.id === report.patientId)?.name ?? report.patientId}</strong><small>{report.panelName} · {report.source}</small></span></a></td>
      <td><Badge status={report.status} /></td>{!compact && <td>{displayDate(report.reportDate)}</td>}
      <td>{displayDate(report.updatedAt, true)}</td>
      <td><a className="icon-button" aria-label={'Open ' + report.source} href={reportLink(report.id)}><ArrowUpRight size={17} /></a></td>
    </tr>)}</tbody>
  </table></div>;
}

function Inbox({ data, initialFilter, openUpload }: { data: Workspace; initialFilter: string; openUpload: () => void }) {
  const [query, setQuery] = useState('');
  const [status, setStatus] = useState(initialFilter);
  const reports = data.reports.filter(report => {
    const patient = data.patients.find(item => item.id === report.patientId);
    return (status === 'all' || (status === 'open' ? isOpen(report.status) : status === report.status)) &&
      [report.source, report.panelName, patient?.id, patient?.name].some(value => value?.toLowerCase().includes(query.trim().toLowerCase()));
  });
  return <>
    <Heading title="Report inbox" text="Find reports, review OCR drafts, and see which items have been closed."
      action={<button className="button primary" onClick={openUpload}><Plus size={17} /> Upload report</button>} />
    <section className="card">
      <div className="filters"><SearchBox value={query} change={setQuery} label="Search reports or patients" />
        <label className="select-inline"><span>Status</span><select value={status} onChange={event => setStatus(event.target.value)}>
          <option value="all">All statuses</option><option value="open">Awaiting review</option><option value="approved">Approved</option><option value="rejected">Rejected</option>
        </select></label></div>
      {reports.length ? <ReportTable reports={reports} patients={data.patients} /> :
        <div className="empty"><FolderOpen size={27} /><h3>No matching reports</h3><p>Change the filters or add a synthetic report.</p></div>}
    </section>
  </>;
}

function SearchBox({ value, change, label }: { value: string; change: (value: string) => void; label: string }) {
  return <label className="searchbox"><Search size={18} /><input type="search" value={value} aria-label={label} placeholder={label} onChange={event => change(event.target.value)} /></label>;
}

function Timeline({ data }: { data: Workspace }) {
  const [patient, setPatient] = useState('');
  const [query, setQuery] = useState('');
  const term = query.trim().toLowerCase();
  const selected = data.patients.find(item => item.id === patient);
  const reports = data.reports.filter(report => {
    if (report.status !== 'approved' || (patient && report.patientId !== patient)) return false;
    const person = data.patients.find(item => item.id === report.patientId);
    return !term || report.patientId.toLowerCase().includes(term) || person?.name.toLowerCase().includes(term) ||
      report.panelName.toLowerCase().includes(term) ||
      report.results?.some(row => row.code.toLowerCase().includes(term) || row.name.toLowerCase().includes(term));
  }).sort((a, b) => b.reportDate.localeCompare(a.reportDate) || b.updatedAt.localeCompare(a.updatedAt));
  return <>
    <Heading title="Patient timeline" text="Search approved results by patient ID, patient name, or test." />
    <section className="card">
      <div className="filters"><SearchBox value={query} change={setQuery} label="Search patients or tests" />
        <label className="select-inline"><span>Patient</span><select value={patient} onChange={event => setPatient(event.target.value)}>
          <option value="">All demo patients</option>{data.patients.map(item => <option value={item.id} key={item.id}>{item.name} · {item.id}</option>)}
        </select></label></div>
      {reports.length === 0 ? <div className="empty"><UsersRound size={27} /><h3>No approved results</h3>
        <p>{selected ? selected.name + ' has no matching approved reports.' : 'Approved reports appear here after source verification.'}</p></div> :
        <div className="timeline">{reports.map(report => <article key={report.id}>
          <div className="timeline-head"><div><p>{displayDate(report.reportDate)} · {report.panelName}</p><h3>{data.patients.find(item => item.id === report.patientId)?.name} <span>· {report.patientId}</span></h3></div>
            <a href={reportLink(report.id)} className="button secondary">Open report <ArrowUpRight size={15} /></a></div>
          <div className="result-strip">{report.results?.map(row => <div key={row.code}><small>{data.tests.some(test => test.code === row.code) ? row.code : row.name}</small>
            <strong>{row.value} <span>{row.unit}</span></strong><span className={'flag ' + row.flag.toLowerCase()}>{row.flag}</span></div>)}</div>
        </article>)}</div>}
    </section>
  </>;
}

export function Downloads({ id }: { id: string }) {
  return <div className="downloads">
    <a className="button secondary" href={'/api/reports/' + id + '/export/csv'}><ArrowDownToLine size={15} /> CSV</a>
    <a className="button secondary" href={'/api/reports/' + id + '/export/fhir'}><ArrowDownToLine size={15} /> FHIR R4</a>
  </div>;
}

const fillLabels = {
  in_progress: 'Fill in progress', draft_verified: 'Draft verified · awaiting staff save',
  blocked: 'Fill blocked', partial_fill: 'Partial fill · review required', unverified: 'Fill interrupted · recheck the draft',
};

function Exchange({ data }: { data: Workspace }) {
  const approved = data.reports.filter(report => report.status === 'approved');
  return <>
    <Heading title="HMIS exchange" text="Download approved lab transcriptions for a mapped import into your HMIS." />
    <div className="exchange-info card"><div><FileBox size={22} /><div><h3>CSV import</h3><p>One row per test with the patient ID, original unit, printed range, and source checksum.</p></div></div>
      <div><Activity size={22} /><div><h3>FHIR R4 collection</h3><p>A DiagnosticReport and linked Observations with the original image attached. Use your vendor’s sandbox to validate mapping.</p></div></div></div>
    <section className="card"><div className="card-head"><div><h2>Ready to export</h2><p>Only approved reports appear here.</p></div></div>
      {approved.length === 0 ? <div className="empty"><ArrowDownToLine size={27} /><h3>No approved exports yet</h3><p>Approve a report in the inbox to download it.</p>
        <a className="button secondary" href="#inbox">Open inbox <ArrowRight size={16} /></a></div> :
        <ul className="export-list">{approved.map(report => <li key={report.id}><a href={reportLink(report.id)} className="file-link">
          <span className="sample-icon"><FileText size={19} /></span><span><strong>{data.patients.find(item => item.id === report.patientId)?.name}</strong>
          <small>{report.patientId} · {report.panelName} · {displayDate(report.reportDate)}</small>
          {report.fillStatus && <small>{fillLabels[report.fillStatus]}</small>}</span></a>
          {data.hmisDemoEnabled && report.panelId === 'CBC' && <a className="button secondary"
            href={`/hmis-demo.html#${new URLSearchParams({ order: report.id, patient: report.patientId })}`}
            target="_blank" rel="noopener noreferrer">Open in HMIS demo</a>}
          <Downloads id={report.id} /></li>)}</ul>}
    </section>
  </>;
}

export function EventList({ events }: { events: { action: string; at: string; detail: string; href?: string; subject?: string }[] }) {
  return events.length === 0 ? <div className="empty"><History size={28} /><h3>No activity yet</h3><p>Events appear when you work on a report.</p></div> :
    <ol className="events">{events.map((event, index) => <li key={event.at + event.action + index}>
      <span className="sample-icon"><Clock3 size={16} /></span><div><strong>{event.action}{event.subject ? ' · ' + event.subject : ''}</strong><p>{event.detail}</p></div>
      <time dateTime={event.at}>{displayDate(event.at, true)}</time>{event.href && <a className="icon-button" href={event.href} aria-label="Open event report"><ArrowUpRight size={15} /></a>}
    </li>)}</ol>;
}

function UploadDialog({ data, close, submit }: { data: Workspace; close: () => void; submit: (form: FormData) => Promise<void> }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [query, setQuery] = useState('');
  const [selected, setSelected] = useState('');
  const panels = data.panels.filter(panel =>
    [panel.name, panel.category, panel.template, panel.group].join(' ').toLowerCase().includes(query.trim().toLowerCase()));
  return <Dialog title="Upload a lab report" close={() => { if (!busy) close(); }}>
    <form className="dialog-form" onSubmit={async event => {
      event.preventDefault();
      const form = new FormData(event.currentTarget);
      setError('');
      setBusy(true);
      try { await submit(form); } catch (err) { setError(message(err)); } finally { setBusy(false); }
    }}>
      <p>Upload one synthetic lab report image. OCR will draft the fields it recognizes.</p>
      <label>Patient<select name="patientId" required disabled={busy}><option value="">Select demo patient</option>
        {data.patients.map(person => <option value={person.id} key={person.id}>{person.name} · {person.id}</option>)}</select></label>
      {data.panels.length > 0 && <>
        <SearchBox label="Search lab tests or templates" value={query} change={value => { setQuery(value); setSelected(''); }} />
        <label>Report type<select name="panelId" required value={selected} disabled={busy} onChange={event => setSelected(event.target.value)}>
          <option value="">Select report type</option>
          <option value="cbc">CBC · Built-in sample format</option>
          {panels.map(panel => <option key={panel.id} value={panel.id}>
            {[panel.name, panel.category, panel.template === panel.name ? '' : panel.template].filter(Boolean).join(' · ')}
          </option>)}
        </select><small>{query.trim() ? `${panels.length} matching catalog entries` : `${data.panels.length} catalog entries`}</small></label>
      </>}
      <label>Report image<input name="image" type="file" required accept="image/png,image/jpeg" disabled={busy} /><small>JPEG or PNG, up to 4 MB</small></label>
      <label className="check-label"><input type="checkbox" name="synthetic" value="true" required disabled={busy} /> This file contains synthetic information only.</label>
      {error && <p role="alert" className="feedback error">{error}</p>}
      <div className="dialog-actions"><button className="button secondary" type="button" onClick={close} disabled={busy}>Cancel</button>
        <button className="button primary" disabled={busy}>{busy ? <RefreshCw size={16} className="spin" /> : <UploadCloud size={16} />}{busy ? 'Reading report…' : 'Upload and extract'}</button></div>
    </form>
  </Dialog>;
}

function ResetDialog({ close, submit }: { close: () => void; submit: () => Promise<void> }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  return <Dialog title="Reset this demo workspace?" close={() => { if (!busy) close(); }}>
    <div className="dialog-form"><p>This deletes all reports, source images, and activity in this browser’s workspace.</p>
      {error && <p className="feedback error" role="alert">{error}</p>}
      <div className="dialog-actions"><button className="button secondary" onClick={close} disabled={busy}>Cancel</button>
        <button className="button danger" disabled={busy} onClick={async () => {
          setBusy(true); try { await submit(); } catch (err) { setError(message(err)); } finally { setBusy(false); }
        }}>Reset workspace</button></div></div>
  </Dialog>;
}
