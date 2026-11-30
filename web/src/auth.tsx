// Auth state shared via context: App.tsx loads it once from /auth/status.
import { createContext, useContext } from "react";
import type { AuthStatus } from "./api/client";

export const AuthContext = createContext<AuthStatus | null>(null);

/** Current auth status, or null while unknown / the request failed. */
export function useAuth(): AuthStatus | null {
  return useContext(AuthContext);
}
