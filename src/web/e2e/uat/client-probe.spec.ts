// UAT t11: probe of the client screens in each state (wording check). Output uat-out/survey-client-<lng>.json
import { test, snap, saveSnaps, uatSignIn } from './uat-support';
import type { Snap } from './uat-support';
import { qaClient, qaFreelancer } from './uat-data';
import { askApi, deliverApi, finishDesign, handoverUrl, seedPairs, serviceUrl, signInPage, startWork, reviseApi } from '../b3-support';
import type { Client, Freelancer } from '../b3-support';

test('client probe', async ({ page, lng }) => {
  test.setTimeout(280_000);
  const res: Snap[] = [];
  const c = (await qaClient('probe', lng)) as unknown as Client, f = (await qaFreelancer('probe', lng, true)) as unknown as Freelancer;
  const s = await seedPairs(c, 'p8m6probe', 2, lng);
  const [p1, p2] = s.pairs;
  await signInPage(page, c);
  const go = async (name: string, url: string) => { await page.goto(url); await snap(page, lng, 'client', name, res); };
  await go('home', '/client');
  await go('projects', '/client/projects');
  await go('project', `/client/projects/${s.projectId}`);
  await go('service-submitted', serviceUrl(s.projectId, p1.designId));
  await go('service-waiting', serviceUrl(s.projectId, p1.implId));
  await startWork(f, p1.designId);
  await askApi(f, p1.designId);
  await go('service-ask', serviceUrl(s.projectId, p1.designId));
  await deliverApi(f, p2.designId).catch(() => undefined);
  await startWork(f, p2.designId);
  await deliverApi(f, p2.designId, 'QA design 2');
  await go('service-delivered', serviceUrl(s.projectId, p2.designId));
  await reviseApi(c, p2.designId);
  await go('service-revision', serviceUrl(s.projectId, p2.designId));
  await go('chat', `/client/projects/${s.projectId}/chat`);
  await go('notifications', '/client/notifications');
  await go('notif-prefs', '/client/notifications/preferences');
  await go('account', '/client/account');
  await go('wizard-new', '/client/projects/new');
  saveSnaps('client', lng, res);
  void finishDesign; void handoverUrl; void uatSignIn;
});
