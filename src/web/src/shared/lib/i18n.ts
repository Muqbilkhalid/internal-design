import i18n from 'i18next';
import { initReactI18next } from 'react-i18next';
import arCommon from '../../locales/ar/common.json';
import enCommon from '../../locales/en/common.json';
import arB2 from '../../locales/ar/b2.json';
import enB2 from '../../locales/en/b2.json';
import arDetail from '../../locales/ar/detail.json';
import enDetail from '../../locales/en/detail.json';
import arQueue from '../../locales/ar/queue.json';
import enQueue from '../../locales/en/queue.json';
import arFreelancer from '../../locales/ar/freelancer.json';
import enFreelancer from '../../locales/en/freelancer.json';
import arDelivery from '../../locales/ar/delivery.json';
import enDelivery from '../../locales/en/delivery.json';
import arAdminDelivery from '../../locales/ar/adminDelivery.json';
import enAdminDelivery from '../../locales/en/adminDelivery.json';
import arChat from '../../locales/ar/chat.json';
import enChat from '../../locales/en/chat.json';
import arNotifications from '../../locales/ar/notifications.json';
import arDash from '../../locales/ar/dashboards.json';
import enNotifications from '../../locales/en/notifications.json';
import enDash from '../../locales/en/dashboards.json';
import arClientDelivery from '../../locales/ar/clientDelivery.json';
import enClientDelivery from '../../locales/en/clientDelivery.json';
import arSms from '../../locales/ar/smsSettings.json';
import enSms from '../../locales/en/smsSettings.json';

/** p11: the SMS settings page strings; its admin nav label/hint join the existing `admin` group. */
function withSms<B extends { admin: { nav: object; navHint: object } }>(base: B, sms: typeof enSms) {
  return {
    ...base,
    smsSettings: sms.smsSettings,
    userLock: sms.userLock,
    accountLocked: sms.accountLocked,
    admin: { ...base.admin, nav: { ...base.admin.nav, ...sms.admin.nav }, navHint: { ...base.admin.navHint, ...sms.admin.navHint } },
  };
}

/** B2 strings live in `b2.json`; its `errors` and `fieldErrors` join the shared groups, the rest are new top-level groups. */
function withB2<C extends { errors: object; fieldErrors: object }, B extends { errors: object; fieldErrors: object }>(common: C, b2: B) {
  return {
    ...common,
    ...b2,
    errors: { ...common.errors, ...b2.errors },
    fieldErrors: { ...common.fieldErrors, ...b2.fieldErrors },
  } as C & B;
}

export type Language = 'ar' | 'en';
export const LANGUAGE_KEY = 'masar.lang';
export const DEFAULT_LANGUAGE: Language = 'ar';

/** Western digits in both languages (design-system 6.3): never plain `ar-SA`. */
export const INTL_LOCALE: Record<Language, string> = { ar: 'ar-SA-u-ca-gregory-nu-latn', en: 'en-SA' };

export const dirOf = (lng: Language): 'rtl' | 'ltr' => (lng === 'ar' ? 'rtl' : 'ltr');

/** Normalizes any spelling (the API returns `AR` / `EN`, the UI uses `ar` / `en`); unknown -> Arabic. */
export function toLanguage(value: string | null | undefined): Language {
  const v = value?.toLowerCase();
  return v === 'en' || v === 'ar' ? v : DEFAULT_LANGUAGE;
}

/** The value the API expects in `preferredLanguage` fields. */
export const toApiLanguage = (lng: Language): 'AR' | 'EN' => (lng === 'en' ? 'EN' : 'AR');

export function applyDocumentLanguage(lng: Language): void {
  document.documentElement.lang = lng;
  document.documentElement.dir = dirOf(lng);
}

function readStored(): Language {
  try {
    return toLanguage(localStorage.getItem(LANGUAGE_KEY));
  } catch {
    return DEFAULT_LANGUAGE;
  }
}

/** Changes language, persists the choice (a UI preference, not a token) and updates <html lang dir>. */
export async function setLanguage(lng: Language): Promise<void> {
  try {
    localStorage.setItem(LANGUAGE_KEY, lng);
  } catch {
    /* storage unavailable: the choice just isn't persisted */
  }
  await i18n.changeLanguage(lng);
}

/**
 * P3M7-1: the language the user picks last wins and is saved to the account. A pick made on this device is kept
 * under UNSAVED_PICK_KEY until the account has it (saved at once when signed in, else at the next sign-in/restore).
 */
export const UNSAVED_PICK_KEY = 'masar.lang.unsaved';

/** A language chosen by the user (switch, sign-up form): applies it and marks it as not yet saved to the account. */
export async function pickLanguage(lng: Language): Promise<void> {
  try {
    localStorage.setItem(UNSAVED_PICK_KEY, lng);
  } catch {
    /* storage unavailable */
  }
  await setLanguage(lng);
}

export function unsavedPick(): Language | null {
  try {
    const v = localStorage.getItem(UNSAVED_PICK_KEY);
    return v ? toLanguage(v) : null;
  } catch {
    return null;
  }
}

export function clearUnsavedPick(): void {
  try {
    localStorage.removeItem(UNSAVED_PICK_KEY);
  } catch {
    /* storage unavailable */
  }
}

export function formatNumber(value: number, options?: Intl.NumberFormatOptions): string {
  return new Intl.NumberFormat(INTL_LOCALE[toLanguage(i18n.language)], options).format(value);
}

void i18n.use(initReactI18next).init({
  lng: readStored(),
  fallbackLng: DEFAULT_LANGUAGE,
  supportedLngs: ['ar', 'en'],
  defaultNS: 'common',
  ns: ['common'],
  resources: {
    ar: { common: withSms({ ...withB2(arCommon, arB2), ...arDetail, ...arQueue, ...arFreelancer, ...arDelivery, ...arClientDelivery, ...arAdminDelivery, chat: arChat.chat, notifications: arNotifications.notifications, ...arDash, errors: { ...withB2(arCommon, arB2).errors, ...arChat.errors } }, arSms) },
    en: { common: withSms({ ...withB2(enCommon, enB2), ...enDetail, ...enQueue, ...enFreelancer, ...enDelivery, ...enClientDelivery, ...enAdminDelivery, chat: enChat.chat, notifications: enNotifications.notifications, ...enDash, errors: { ...withB2(enCommon, enB2).errors, ...enChat.errors } }, enSms) },
  },
  interpolation: { escapeValue: false },
  react: { useSuspense: false },
});

applyDocumentLanguage(toLanguage(i18n.language));
i18n.on('languageChanged', (lng) => applyDocumentLanguage(toLanguage(lng)));

export default i18n;
