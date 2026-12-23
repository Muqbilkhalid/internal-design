import { useCallback } from 'react';
import { useSearchParams } from 'react-router';

/** List filters kept in the URL (`?status=..&page=2`), so a dashboard card, a reload and the back button all work. */
export function useUrlFilters() {
  const [params, setParams] = useSearchParams();
  const get = (k: string) => params.get(k) ?? '';
  const page = Math.max(1, Number(params.get('page')) || 1);
  /** Sets or clears (empty value) keys; the page goes back to 1 unless `page` is part of the patch. */
  const set = useCallback(
    (patch: Record<string, string | undefined>) =>
      setParams(
        (prev) => {
          const n = new URLSearchParams(prev);
          for (const [k, v] of Object.entries(patch)) {
            if (v) n.set(k, v);
            else n.delete(k);
          }
          if (!('page' in patch)) n.delete('page');
          return n;
        },
        { replace: true },
      ),
    [setParams],
  );
  return { get, set, page, key: params.toString() };
}
export type UrlFilters = ReturnType<typeof useUrlFilters>;

/** `true` / `false` in the URL -> boolean, anything else -> undefined. */
export const boolParam = (v: string): boolean | undefined => (v === 'true' ? true : v === 'false' ? false : undefined);
