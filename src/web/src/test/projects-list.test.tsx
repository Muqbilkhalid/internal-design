import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { tokenStore } from '../api/tokens';
import type { SessionUser } from '../features/auth/roles';
import { setLanguage } from '../shared/lib/i18n';
import { empty, json, mockApi, problem, renderApp } from './helpers';

const client: SessionUser = { role: 'client', name: 'Sara Ali', email: 'sara@example.com', emailVerified: true, language: 'en' };
const item = (id: string, status: string, over: Record<string, unknown> = {}) => ({
  id, reference: `PRJ-2026-00000${id}`, title: `Project ${id}`, status, cityId: 'c1', cityNameAr: 'الرياض', cityNameEn: 'Riyadh', serviceCount: 2,
  submittedAt: status === 'DRAFT' ? null : '2026-12-20T10:00:00Z', createdAt: '2026-12-19T10:00:00Z', updatedAt: '2026-12-20T10:00:00Z', ...over,
});
const page = (items: unknown[]) => json({ items, page: 1, pageSize: 20, total: items.length });

beforeEach(async () => {
  await setLanguage('en');
  tokenStore.set({ accessToken: 'access-1' });
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

describe('client projects list', () => {
  it('shows status, services count and draft vs sent', async () => {
    mockApi({ 'GET /api/v1/projects': () => page([item('1', 'DRAFT', { serviceCount: 0 }), item('2', 'ACTIVE')]) });
    renderApp('/client/projects', client);
    const draft = (await screen.findByText('Project 1')).closest('tr')!;
    expect(within(draft).getByText('Draft')).toBeInTheDocument();
    expect(within(draft).getByText('Draft, not sent yet')).toBeInTheDocument();
    expect(within(draft).getByText('No services yet')).toBeInTheDocument();
    expect(within(draft).getByRole('link', { name: 'Continue draft' })).toHaveAttribute('href', '/client/projects/1/wizard/1');
    const active = screen.getByText('Project 2').closest('tr')!;
    expect(within(active).getByText('Active')).toBeInTheDocument();
    expect(within(active).getByText('2 services')).toBeInTheDocument();
    expect(within(active).getByText(/^Sent /)).toBeInTheDocument();
    expect(within(active).getByRole('link', { name: 'Open' })).toHaveAttribute('href', '/client/projects/2');
  });

  it('filters by tab and searches (query sent to the API)', async () => {
    const calls = mockApi({ 'GET /api/v1/projects': () => page([item('1', 'DRAFT')]) });
    const user = userEvent.setup();
    renderApp('/client/projects', client);
    await screen.findByText('Project 1');
    await user.click(screen.getByRole('tab', { name: 'Drafts' }));
    await user.type(screen.getByPlaceholderText('Search by title or reference'), 'villa{enter}');
    await screen.findByText('Project 1');
    const last = calls.filter((c) => c.path === '/api/v1/projects').at(-1)!;
    expect(last.query.get('Status')).toBe('DRAFT');
    expect(last.query.get('Q')).toBe('villa');
  });

  it('shows the empty state and the error state with retry', async () => {
    let fail = true;
    mockApi({ 'GET /api/v1/projects': () => (fail ? problem(500, 'internal_error') : page([])) });
    const user = userEvent.setup();
    renderApp('/client/projects', client);
    expect(await screen.findByText('The server had a problem. Try again later')).toBeInTheDocument();
    fail = false;
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByText(/You have no projects yet/)).toBeInTheDocument();
  });

  it('deletes a draft after confirming', async () => {
    const calls = mockApi({ 'GET /api/v1/projects': () => page([item('1', 'DRAFT')]), 'DELETE /api/v1/projects/1': () => empty() });
    const user = userEvent.setup();
    renderApp('/client/projects', client);
    await user.click(await screen.findByRole('button', { name: 'Delete draft' }));
    const dialog = screen.getByRole('alertdialog');
    expect(dialog).toHaveTextContent('Delete the draft "Project 1"?');
    await user.click(within(dialog).getByRole('button', { name: 'Delete' }));
    await vi.waitFor(() => expect(calls.some((c) => c.method === 'DELETE')).toBe(true));
  });

  it('renders Arabic labels and the Arabic city', async () => {
    await setLanguage('ar');
    mockApi({ 'GET /api/v1/projects': () => page([item('2', 'ACTIVE')]) });
    renderApp('/client/projects', { ...client, language: 'ar' });
    expect(await screen.findByText('نشط')).toBeInTheDocument();
    expect(screen.getByText('الرياض')).toBeInTheDocument();
    expect(screen.getByText('2 خدمتان'.replace('2 ', ''))).toBeInTheDocument();
  });
});
