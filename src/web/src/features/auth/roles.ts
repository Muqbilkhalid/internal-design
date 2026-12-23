export type Role = 'client' | 'freelancer' | 'admin';

export interface SessionUser {
  role: Role;
  /** The account id (from GET /me); used to hide actions on the signed-in admin's own row. */
  id?: string;
  name?: string;
  email?: string | null;
  emailVerified?: boolean;
  /** Normalized UI language (`ar` | `en`). */
  language?: 'ar' | 'en';
}

export const roleHome: Record<Role, string> = {
  client: '/client',
  freelancer: '/freelancer',
  admin: '/admin',
};

/** API role names (Client, Freelancer, Admin). A user with several roles lands on the highest one. */
export function roleFromApi(roles: readonly string[]): Role | null {
  const lower = roles.map((r) => r.toLowerCase());
  if (lower.includes('admin')) return 'admin';
  if (lower.includes('freelancer')) return 'freelancer';
  if (lower.includes('client')) return 'client';
  return null;
}

/** A deep link is honoured only when it belongs to the signed-in role's area. */
export function targetFor(role: Role, from: unknown): string {
  const home = roleHome[role];
  return typeof from === 'string' && (from === home || from.startsWith(`${home}/`)) ? from : home;
}
