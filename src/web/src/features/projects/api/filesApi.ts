import { api, unwrap } from '../../../api/client';
import type { components } from '../../../api/generated/schema';

export type FileInfo = components['schemas']['FileDto'];
/** `PROJECT_REFERENCE` for project references; `CLIENT_DESIGN` for the client's own design files. */
export type FilePurpose = 'PROJECT_REFERENCE' | 'CLIENT_DESIGN' | 'DELIVERABLE' | 'CHAT_ATTACHMENT' | 'INFO_REPLY';

/** Extensions the API accepts (NFR-05, `UploadRules` in the API); the server also checks the real file signature. */
export const ALLOWED_EXTENSIONS = [
  'jpg', 'jpeg', 'png', 'webp', 'heic', 'pdf', 'dwg', 'dxf', 'skp', 'doc', 'docx', 'xls', 'xlsx', 'ppt', 'pptx', 'zip', 'mp4',
] as const;
/** The API default (`Uploads:MaxBytes`); the server answers 422 `file_too_large` if its own limit is lower. */
export const MAX_UPLOAD_MB = 50;

export const extensionOf = (name: string): string => (name.includes('.') ? name.split('.').pop()!.toLowerCase() : '');

/** Client-side pre-check so an obviously wrong file is not sent. Returns an error key or null. */
export function checkFile(file: File): 'typeNotAllowed' | 'tooLarge' | null {
  if (!(ALLOWED_EXTENSIONS as readonly string[]).includes(extensionOf(file.name))) return 'typeNotAllowed';
  if (file.size > MAX_UPLOAD_MB * 1024 * 1024) return 'tooLarge';
  return null;
}

/** `POST /files` (multipart). The bytes are scanned before the answer; 422 `file_infected` etc. come as ApiError. */
export async function uploadFile(file: File, purpose: FilePurpose): Promise<FileInfo> {
  const form = new FormData();
  form.append('purpose', purpose);
  form.append('file', file, file.name);
  return unwrap(
    await api.POST('/api/v1/files', { body: {} as never, bodySerializer: () => form }),
  );
}
