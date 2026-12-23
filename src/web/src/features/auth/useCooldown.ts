import { useCallback, useEffect, useState } from 'react';

/** Resend timer: `left` counts down from `start` seconds to 0; `restart(n)` starts it again. */
export function useCooldown(start: number) {
  const [left, setLeft] = useState(start);
  useEffect(() => {
    if (left <= 0) return;
    const id = setTimeout(() => setLeft((s) => s - 1), 1000);
    return () => clearTimeout(id);
  }, [left]);
  const restart = useCallback((seconds: number) => setLeft(seconds), []);
  return { left, restart };
}
