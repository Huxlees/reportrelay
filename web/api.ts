export type Status = 'needs_review' | 'extraction_failed' | 'approved' | 'rejected';
export type Patient = { id: string; name: string; alias: string };
export type Test = { code: string; name: string };
export type Row = { code: string; value: string; unit: string; range: string; rangeUnit: string; omitted?: boolean };
export type CatalogField = { code: string; name: string; section: string; units: string[]; numeric: boolean };
export type CatalogPanel = { id: string; name: string; group: string; category: string; template: string };
export type Audit = { at: string; action: string; detail: string };
export type Source = { number: number; name: string; mime: string; sha256: string; addedAt: string; ocrText?: string };
export type Summary = {
  id: string; patientId: string; status: Status; reportDate: string; updatedAt: string; createdAt: string;
  source: string; panelName: string; panelId: string; issues: number;
  fillStatus?: 'in_progress' | 'draft_verified' | 'blocked' | 'partial_fill' | 'unverified' | null;
  results: (Pick<Row, 'code' | 'unit' | 'value'> & { flag: string; name: string })[] | null; audit: Audit[];
};
export type Report = Omit<Summary, 'source' | 'panelName' | 'panelId' | 'issues' | 'results'> & {
  revision: number; note: string; sources: Source[]; rows: Row[]; extracted: { text: string; date: string; rows: Row[] };
  approvedAt: string | null;
  definition?: (CatalogPanel & { fields: CatalogField[] }) | null;
};
export type Workspace = {
  patients: Patient[]; tests: Test[]; reports: Summary[]; hmisDemoEnabled: boolean;
  panels: (CatalogPanel & { count: number })[]; catalogRows: number; unlabeledRows: number;
};
export type Details = { report: Report; flags: string[] };

export class ApiError extends Error {
  constructor(message: string, readonly status: number) { super(message); }
}

export async function api<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers);
  headers.set('X-ReportRelay', 'demo');
  if (typeof init.body === 'string') headers.set('Content-Type', 'application/json');
  const response = await fetch('/api' + path, { ...init, headers });
  if (!response.ok) {
    const result = await response.json().catch(() => ({}));
    throw new ApiError(result.detail ?? result.title ?? 'The request did not complete. Try again.', response.status);
  }
  return response.status === 204 ? undefined as T : response.json();
}

export async function requestOcr<T extends object>(path: string, init: RequestInit): Promise<T> {
  const headers = new Headers(init.headers);
  headers.set('Prefer', 'respond-async');
  const submit = () => api<T | { jobId: string }>(path, { ...init, headers });
  const result = await submit().catch(async error => {
    if (!(error instanceof ApiError) || error.status !== 401) throw error;
    await api('/session', { method: 'POST' });
    return submit();
  });
  if (!('jobId' in result)) return result;

  const deadline = Date.now() + 75_000;
  while (Date.now() < deadline) {
    await new Promise(resolve => window.setTimeout(resolve, 1600));
    try {
      const next = await api<T | { jobId: string }>('/ocr/' + result.jobId, {
        signal: AbortSignal.timeout(8_000),
      });
      if (!('jobId' in next)) return next;
    } catch (error) {
      if (!(error instanceof TypeError ||
        (error instanceof DOMException && error.name === 'TimeoutError') ||
        (error instanceof ApiError && [502, 504].includes(error.status)))) throw error;
    }
  }
  throw new Error('The OCR status could not be confirmed. Check the report inbox before retrying.');
}

export const message = (error: unknown) => error instanceof TypeError
  ? 'The connection was interrupted. Check the report inbox before retrying.'
  : error instanceof Error ? error.message : 'The request did not complete.';
export const isOpen = (status: Status) => status === 'needs_review' || status === 'extraction_failed';

export function displayDate(value: string, time = false) {
  if (!value) return '—';
  return new Intl.DateTimeFormat('en-IN', time
    ? { day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit' }
    : { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' }).format(new Date(value));
}
