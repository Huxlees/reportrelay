import { Fragment, useEffect, useState, type FormEvent } from 'react';
import { ArrowLeft, Check, ChevronRight, FileImage, History, Maximize2, RefreshCw, Save, UploadCloud, XCircle } from 'lucide-react';
import { api, ApiError, displayDate, isOpen, message, requestOcr, type Details, type Report, type Row, type Workspace } from './api';
import { Badge, Dialog, Downloads, EventList, Heading } from './App';

type Props = { id: string; workspace: Workspace; refresh: () => Promise<void>; notice: (text: string) => void };

export function Review({ id, workspace, refresh, notice }: Props) {
  const [details, setDetails] = useState<Details>();
  const [draft, setDraft] = useState<Report>();
  const [version, setVersion] = useState(1);
  const [attested, setAttested] = useState(false);
  const [busy, setBusy] = useState('');
  const [error, setError] = useState('');
  const [conflict, setConflict] = useState(false);
  const [dialog, setDialog] = useState<'replace' | 'reject'>();
  const [dialogError, setDialogError] = useState('');

  function apply(next: Details) {
    setDetails(next);
    setDraft(next.report);
    setVersion(next.report.sources.at(-1)!.number);
    setAttested(false);
  }

  async function load() {
    setError(''); setConflict(false);
    try { apply(await api<Details>('/reports/' + id)); }
    catch (err) { setError(message(err)); }
  }

  useEffect(() => { void load(); }, [id]);

  async function mutate(suffix: string, method: string, body: object, feedback: string) {
    setError(''); setDialogError(''); setConflict(false); setBusy(suffix || 'save');
    try {
      const request = suffix === '/retry' || suffix === '/replace' ? requestOcr<Details> : api<Details>;
      const next = await request('/reports/' + id + suffix,
        { method, body: body instanceof FormData ? body : JSON.stringify(body) });
      apply(next);
      setDialog(undefined);
      notice(feedback);
      await refresh();
    } catch (err) {
      if (err instanceof ApiError && err.status === 409) setConflict(true);
      if (dialog) setDialogError(message(err)); else setError(message(err));
    } finally { setBusy(''); }
  }

  if (!details || !draft) return <><a className="back-link" href="#inbox"><ArrowLeft size={16} /> Report inbox</a>
    <div className="empty">{error ? <><p role="alert">{error}</p><button className="button secondary" onClick={load}>Retry</button></> :
      <><RefreshCw size={22} className="spin" /><p>Loading report…</p></>}</div></>;

  const { report, flags } = details;
  const definition = report.definition;
  const panelName = definition?.name ?? 'CBC';
  const isEditable = isOpen(report.status);
  const source = report.sources.find(item => item.number === version) ?? report.sources.at(-1)!;
  const current = report.sources.at(-1)!;
  const sourceHref = '/api/reports/' + id + '/sources/' + source.number;
  const uncertain = draft.rows.filter((row, index) => {
    if (row.omitted) return false;
    const field = definition?.fields[index];
    if (!field) return !/^\d+(?:\.\d+)?$/.test(row.value.trim()) || !row.unit.trim();
    if (!field.numeric) return !row.value.trim();
    const unitKey = (unit: string) => unit.replace(/[µμ]/g, 'u');
    return !/^(?:<=|>=|[<>≤≥])?\s*[+-]?(?:\d+(?:\.\d+)?|\.\d+)$/.test(row.value.trim()) ||
      (field.units.length > 0 && !field.units.some(unit => unitKey(unit) === unitKey(row.unit.trim())));
  }).length;
  const selectedName = workspace.patients.find(item => item.id === report.patientId)?.name ?? report.patientId;

  function setRow(index: number, update: Partial<Omit<Row, 'code'>>) {
    setDraft(previous => previous && { ...previous, rows: previous.rows.map((row, i) => i === index ? { ...row, ...update } : row) });
    setAttested(false);
  }

  function save(event: FormEvent<HTMLFormElement>, approve: boolean) {
    event.preventDefault();
    const body = { revision: report.revision, patientId: draft!.patientId, reportDate: draft!.reportDate,
      rows: draft!.rows, note: draft!.note, attested };
    void mutate(approve ? '/approve' : '', approve ? 'POST' : 'PUT', body,
      approve ? 'Report approved. Results are available in the timeline and HMIS exchange.' : 'Draft saved.');
  }

  return <>
    <a className="back-link" href="#inbox"><ArrowLeft size={16} /> Report inbox</a>
    <Heading title={selectedName + ' · ' + panelName + ' report'} text={report.patientId + ' · ' + current.name}
      action={<div className="heading-actions"><Badge status={report.status} />{report.status === 'approved' && <Downloads id={id} />}</div>} />
    {error && <div role="alert" className="feedback error">{error}{conflict && <button className="plain" onClick={load}>Reload report</button>}</div>}
    {report.status === 'extraction_failed' && <div className="feedback caution">
      OCR returned no draft. Retry, replace the photo, or transcribe from a legible source.
      <button className="plain" disabled={!!busy} onClick={() => mutate('/retry', 'POST', { revision: report.revision }, 'OCR retry completed.')}>
        <RefreshCw size={15} className={busy === '/retry' ? 'spin' : ''} /> Retry OCR</button></div>}
    <div className="review-grid">
      <section className="card source-card">
        <div className="card-head"><div><h2>Source image</h2><p>Check the patient, date, values, and units.</p></div>
          <a className="icon-button" href={sourceHref} target="_blank" rel="noreferrer" aria-label="Open full size source"><Maximize2 size={18} /></a></div>
        <div className="source-preview"><a href={sourceHref} target="_blank" rel="noreferrer">
          <img src={sourceHref} alt={'Synthetic ' + panelName + ' source, version ' + source.number} /></a></div>
        <div className="source-meta"><FileImage size={17} /><span>{source.name}</span>
          {report.sources.length > 1 ? <select aria-label="Source version" value={version} onChange={event => { setVersion(Number(event.target.value)); setAttested(false); }}>
            {report.sources.map(item => <option key={item.number} value={item.number}>Version {item.number}</option>)}
          </select> : <small>Version {source.number}</small>}</div>
        {version !== current.number && <p className="archive-notice">Archived source. Switch to version {current.number} to confirm this review.</p>}
        <details className="raw-text"><summary>Source and OCR transcription</summary><p>SHA-256 {source.sha256}</p>
          <pre>{(source.number === current.number ? report.extracted.text : source.ocrText) || 'No OCR text available.'}</pre></details>
        {isEditable && <div className="source-actions"><button className="button secondary" disabled={!!busy} onClick={() => { setDialogError(''); setDialog('replace'); }}>
          <UploadCloud size={16} /> Replace image</button></div>}
      </section>
      <section className="card transcription-card">
        <div className="card-head"><div><h2>{isEditable ? 'Verify transcription' : 'Report transcription'}</h2>
          <p>{isEditable ? 'Only enter information you can read on the source.' : 'Revision ' + report.revision + ' · ' + displayDate(report.updatedAt, true)}</p></div>
          {isEditable && uncertain > 0 && <span className="badge needs_review">{uncertain} to verify</span>}</div>
        <form onSubmit={event => save(event, (event.nativeEvent as SubmitEvent).submitter?.getAttribute('value') === 'approve')}>
          <fieldset disabled={!isEditable || !!busy} className="review-fields">
            <div className="review-meta">
              <label>Patient<select value={draft.patientId} onChange={event => { setDraft({ ...draft, patientId: event.target.value }); setAttested(false); }}>
                {workspace.patients.map(patient => <option value={patient.id} key={patient.id}>{patient.name} · {patient.id}</option>)}</select></label>
              <label>Report date<input type="date" value={draft.reportDate} onChange={event => { setDraft({ ...draft, reportDate: event.target.value }); setAttested(false); }} /></label>
            </div>
            <div className="table-scroll"><table className={'review-table' + (definition ? ' catalog-review-table' : '')}>
              <thead><tr><th>Test</th><th>Value</th><th>Unit</th><th>Printed range</th><th>{isEditable ? 'Range unit' : 'Comparison'}</th></tr></thead>
              <tbody>{draft.rows.map((row, index) => {
                const catalogField = definition?.fields[index];
                const name = catalogField?.name ?? row.code;
                const section = catalogField?.section;
                return <Fragment key={row.code}>
                  {section && section !== definition?.fields[index - 1]?.section &&
                    <tr className="section-row"><th colSpan={5}>{section}</th></tr>}
                  <tr>
                    <th scope="row">{catalogField ? name : <abbr title={workspace.tests.find(test => test.code === row.code)?.name}>{row.code}</abbr>}
                      {catalogField && isEditable && <label className="omit-field"><input type="checkbox" checked={!!row.omitted}
                        aria-label={name + ' not on report'} onChange={event => setRow(index, { omitted: event.target.checked })} /> Not on report</label>}</th>
                    {row.omitted ? <td colSpan={4}>Not on source report</td> : <>
                      {(['value', 'unit', 'range'] as const).map(field => <td key={field}>{isEditable ?
                        <input value={row[field]} aria-label={name + ' ' + field}
                          placeholder={field === 'unit' ? catalogField?.units[0] || '—' : '—'}
                          disabled={field === 'unit' && !!catalogField && catalogField.units.length === 0}
                          title={field === 'unit' ? catalogField?.units.join(' / ') : undefined}
                          inputMode={field === 'value' && !catalogField ? 'decimal' : 'text'}
                          maxLength={field === 'value' ? (catalogField ? 250 : 20) : field === 'unit' ? 32 : 64}
                          className={field === 'value' && !row.value ? 'needs-input' : ''}
                          onChange={event => setRow(index, { [field]: event.target.value })} /> :
                        <span>{row[field] || '—'}{field === 'range' && row.range && row.rangeUnit ? ' ' + row.rangeUnit : ''}</span>}</td>)}
                      <td>{isEditable ? <input value={row.rangeUnit} aria-label={name + ' range unit'} maxLength={32} placeholder="—"
                        onChange={event => setRow(index, { rangeUnit: event.target.value })} /> :
                        <span className={'flag ' + flags[index].toLowerCase()}>{flags[index]}</span>}</td>
                    </>}
                  </tr>
                </Fragment>;
              })}</tbody>
            </table></div>
            <label className="review-note">Review note<textarea maxLength={500} rows={2} value={draft.note}
              placeholder="Optional note about corrections" onChange={event => setDraft({ ...draft, note: event.target.value })} /></label>
            {isEditable && <label className="check-label attestation"><input type="checkbox" checked={attested} disabled={version !== current.number}
              onChange={event => setAttested(event.target.checked)} /> I verified the patient, date, and all values against the legible source.</label>}
          </fieldset>
          {isEditable && <div className="review-actions">
            <button type="button" className="plain reject-link" disabled={!!busy} onClick={() => { setDialogError(''); setDialog('reject'); }}><XCircle size={16} /> Reject</button>
            <div><button className="button secondary" value="save" disabled={!!busy}><Save size={16} /> Save draft</button>
              <button className="button primary" value="approve" disabled={!!busy || !attested || version !== current.number}><Check size={17} /> Approve report</button></div>
          </div>}
        </form>
      </section>
    </div>
    <section className="card review-history"><div className="card-head"><div><h2>Report history</h2><p>Source changes and review decisions.</p></div><History size={20} /></div>
      <EventList events={[...report.audit].reverse()} /></section>
    {dialog && <Dialog title={dialog === 'replace' ? 'Replace the source image' : 'Reject this report'} close={() => { if (!busy) setDialog(undefined); }}>
      <form className="dialog-form" onSubmit={event => {
        event.preventDefault();
        const body = new FormData(event.currentTarget);
        if (dialog === 'replace') { body.set('revision', String(report.revision)); void mutate('/replace', 'POST', body, 'Replacement image added. Review the new draft.'); }
        else void mutate('/reject', 'POST', { revision: report.revision, reason: body.get('reason') }, 'Report rejected.');
      }}>
        {dialog === 'replace' ? <>
          <p>The previous source stays in history. This replaces the current draft with a new OCR transcription.</p>
          <label>Replacement image<input name="image" type="file" accept="image/png,image/jpeg" required disabled={!!busy} /></label>
          <label className="check-label"><input name="synthetic" value="true" type="checkbox" required disabled={!!busy} /> This file contains synthetic information only.</label>
        </> : <label>Reason for rejection<textarea name="reason" required minLength={3} maxLength={500} rows={3} disabled={!!busy} /></label>}
        {dialogError && <div className="feedback error" role="alert">{dialogError}{conflict &&
          <button type="button" className="plain" onClick={() => { setDialog(undefined); void load(); }}>Reload report</button>}</div>}
        <div className="dialog-actions"><button type="button" className="button secondary" disabled={!!busy} onClick={() => setDialog(undefined)}>Cancel</button>
          <button className={'button ' + (dialog === 'replace' ? 'primary' : 'danger')} disabled={!!busy}>
            {busy ? <RefreshCw size={16} className="spin" /> : <ChevronRight size={16} />}
            {dialog === 'replace' ? 'Replace and extract' : 'Reject report'}</button></div>
      </form>
    </Dialog>}
  </>;
}
