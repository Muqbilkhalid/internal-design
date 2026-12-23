import type { ProjectDetail, ProjectRequest } from '../api/projectsApi';

export const STEPS = ['property', 'spaces', 'needs', 'budget', 'references', 'services', 'review'] as const;
export type StepKey = (typeof STEPS)[number];

export interface SpaceRow {
  spaceTypeId: string;
  count: string;
  areaM2: string;
  notes: string;
}
/** Everything the form fields edit, as strings (inputs); `toRequest` turns it into the API body. */
export interface WizardForm {
  title: string;
  propertyTypeId: string;
  cityId: string;
  district: string;
  addressText: string;
  totalAreaM2: string;
  floors: string;
  spaces: SpaceRow[];
  requirements: string;
  styleIds: string[];
  styleNotes: string;
  productNotes: string;
  budgetFrom: string;
  budgetTo: string;
  expectedDate: string;
}

export const emptyForm = (): WizardForm => ({
  title: '', propertyTypeId: '', cityId: '', district: '', addressText: '', totalAreaM2: '', floors: '', spaces: [],
  requirements: '', styleIds: [], styleNotes: '', productNotes: '', budgetFrom: '', budgetTo: '', expectedDate: '',
});

const str = (v: string | number | null | undefined): string => (v === null || v === undefined ? '' : String(v));

export function formFromProject(p: ProjectDetail): WizardForm {
  return {
    title: p.title ?? '',
    propertyTypeId: str(p.propertyTypeId),
    cityId: str(p.cityId),
    district: str(p.district),
    addressText: str(p.addressText),
    totalAreaM2: str(p.totalAreaM2),
    floors: str(p.floors),
    spaces: p.spaces.map((s) => ({ spaceTypeId: s.spaceTypeId, count: str(s.count), areaM2: str(s.areaM2), notes: str(s.notes) })),
    requirements: str(p.requirements),
    styleIds: p.styleIds,
    styleNotes: str(p.styleNotes),
    productNotes: str(p.productNotes),
    budgetFrom: str(p.budgetFromSar),
    budgetTo: str(p.budgetToSar),
    expectedDate: str(p.expectedCompletionDate),
  };
}

const num = (v: string): number | null => (v.trim() === '' || Number.isNaN(Number(v)) ? null : Number(v));
const text = (v: string): string | null => (v.trim() === '' ? null : v.trim());

/** The body of POST/PUT /projects (the whole project is sent each time). */
export function toRequest(f: WizardForm): ProjectRequest {
  return {
    title: f.title.trim(),
    propertyTypeId: f.propertyTypeId || null,
    cityId: f.cityId || null,
    district: text(f.district),
    addressText: text(f.addressText),
    totalAreaM2: num(f.totalAreaM2),
    floors: num(f.floors),
    requirements: text(f.requirements),
    styleNotes: text(f.styleNotes),
    productNotes: text(f.productNotes),
    budgetFromSar: num(f.budgetFrom),
    budgetToSar: num(f.budgetTo),
    expectedCompletionDate: f.expectedDate || null,
    spaces: f.spaces.map((s) => ({ spaceTypeId: s.spaceTypeId, count: num(s.count) ?? 1, areaM2: num(s.areaM2), notes: text(s.notes) })),
    styleIds: f.styleIds,
  };
}

/** Field name -> message key (`wizard.validation.*`). Field names match the API (`spaces.0.count` for rows). */
export type FormErrors = Record<string, string>;

/** Which step shows which field (for the error summary and for jumping to the first error). */
export function stepOfField(field: string): StepKey {
  const f = field.toLowerCase();
  if (['title', 'propertytypeid', 'cityid', 'district', 'addresstext', 'locationlat', 'locationlng'].includes(f)) return 'property';
  if (['totalaream2', 'floors'].includes(f) || f.startsWith('spaces')) return 'spaces';
  if (['requirements', 'styleids', 'stylenotes', 'productnotes'].includes(f)) return 'needs';
  if (['budgetfromsar', 'budgettosar', 'budgetfrom', 'budgetto', 'expectedcompletiondate', 'expecteddate'].includes(f)) return 'budget';
  if (f === 'references') return 'references';
  return 'services';
}

/**
 * Client-side rules, the same as the API's `ProjectValidator`. `forSubmit` adds the fields the API requires to send a
 * project (property type, city, area, requirements). A draft only needs the title.
 */
export function validateForm(f: WizardForm, forSubmit: boolean, today = new Date()): FormErrors {
  const e: FormErrors = {};
  if (!f.title.trim()) e.title = 'titleRequired';
  else if (f.title.trim().length > 150) e.title = 'tooLong';
  if (forSubmit) {
    if (!f.propertyTypeId) e.propertyTypeId = 'propertyTypeRequired';
    if (!f.cityId) e.cityId = 'cityRequired';
    if (!f.totalAreaM2.trim()) e.totalAreaM2 = 'areaRequired';
    if (!f.requirements.trim()) e.requirements = 'requirementsRequired';
  }
  const area = num(f.totalAreaM2);
  if (f.totalAreaM2.trim() && (area === null || area <= 0 || area >= 100_000_000)) e.totalAreaM2 = 'areaInvalid';
  const floors = num(f.floors);
  if (f.floors.trim() && (floors === null || !Number.isInteger(floors) || floors < 1 || floors > 200)) e.floors = 'floorsInvalid';
  if (f.requirements.length > 5000) e.requirements = 'tooLong';
  if (f.styleNotes.length > 1000) e.styleNotes = 'tooLong';
  if (f.productNotes.length > 2000) e.productNotes = 'tooLong';
  if (f.district.length > 100) e.district = 'tooLong';
  if (f.addressText.length > 500) e.addressText = 'tooLong';
  const from = num(f.budgetFrom);
  const to = num(f.budgetTo);
  if (f.budgetFrom.trim() && (from === null || from < 0)) e.budgetFromSar = 'budgetInvalid';
  if (f.budgetTo.trim() && (to === null || to < 0)) e.budgetToSar = 'budgetInvalid';
  if (!e.budgetFromSar && !e.budgetToSar && from !== null && to !== null && from > to) e.budgetToSar = 'budgetOrder';
  if (f.expectedDate) {
    const t = new Date(today.getTime() + 3 * 3600_000).toISOString().slice(0, 10); // today in KSA (UTC+3)
    if (f.expectedDate <= t) e.expectedCompletionDate = 'dateFuture';
  }
  f.spaces.forEach((s, i) => {
    if (!s.spaceTypeId) e[`spaces.${i}.spaceTypeId`] = 'spaceType';
    const c = num(s.count);
    if (c === null || !Number.isInteger(c) || c < 1 || c > 100) e[`spaces.${i}.count`] = 'spaceCount';
    const a = num(s.areaM2);
    if (s.areaM2.trim() && (a === null || a <= 0 || a >= 1_000_000)) e[`spaces.${i}.areaM2`] = 'spaceArea';
  });
  return e;
}

/** Maps the server's `spaces[0].count` keys to the form's `spaces.0.count`, and API names to form names. */
export function normalizeServerField(key: string): string {
  return key.replace(/\[(\d+)\]/g, '.$1');
}

export const LINK_RE = /^https:\/\/\S+$/i;
