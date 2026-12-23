import { useCallback } from 'react';
import { useLocation, useNavigate } from 'react-router';
import { useAuth } from './AuthContext';
import type { SignInOutcome } from './authService';
import { targetFor } from './roles';

/** After a first factor: an admin goes to the second-factor page, everyone else lands on their home. */
export function useAuthFlow() {
  const { completeSignIn } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const from = (location.state as { from?: string } | null)?.from;

  const finish = useCallback(
    async (result: SignInOutcome | { kind: 'tokens'; tokens: { accessToken: string } }, to?: string) => {
      if (result.kind === 'mfa') {
        await navigate('/auth/mfa', { replace: true, state: { challenge: result.challenge, from } });
        return;
      }
      const user = await completeSignIn(result.tokens);
      await navigate(to ?? targetFor(user.role, from), { replace: true });
    },
    [completeSignIn, navigate, from],
  );

  return { finish, from };
}
