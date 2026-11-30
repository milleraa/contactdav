import { useEffect, useMemo, useState } from "react";
import { HashRouter, Navigate, Route, Routes } from "react-router-dom";
import { Box, Button, CssBaseline, Paper, ThemeProvider, Typography } from "@mui/material";
import ContactListPage from "./pages/ContactListPage";
import ContactEditPage from "./pages/ContactEditPage";
import EventsPage from "./pages/EventsPage";
import TokensPage from "./pages/TokensPage";
import { authStatus, type AuthStatus } from "./api/client";
import { AuthContext } from "./auth";
import { LocaleContext, isLocale, storedLocale, useLocale, useLocaleState } from "./i18n";
import { ThemeModeContext, buildTheme, useThemeMode } from "./theme";

const UNAUTHORIZED_EVENT = "davx-unauthorized";

export default function App() {
  const [auth, setAuth] = useState<AuthStatus | null>(null);
  const [loginRequired, setLoginRequired] = useState(false);
  const { mode, resolved, setMode } = useThemeMode();
  const { locale, setLocale, t } = useLocale();
  // Rebuild the theme only when the resolved palette actually changes;
  // "system" updates live via the matchMedia listener in useThemeMode.
  const theme = useMemo(() => buildTheme(resolved), [resolved]);

  // Keep the browser tab title in the active locale.
  useEffect(() => {
    document.title = t("app.title");
  }, [locale]);

  // Fetch the session state once on boot. Failures (no auth backend in local
  // dev, or a proxy serving HTML) are ignored: the app works anonymously.
  useEffect(() => {
    let cancelled = false;
    authStatus()
      .then((status) => {
        if (cancelled) return;
        setAuth(status);
        // The server locale is the fallback when the user has not picked a
        // language; it is applied without persisting it as a user choice.
        if (storedLocale() === null && isLocale(status.locale)) {
          setLocale(status.locale, false);
        }
      })
      .catch(() => {
        // ignore: stay "unknown", render the app normally
      });
    return () => {
      cancelled = true;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // Any 401 from the API (OIDC session expired, or no cached Basic
  // credentials) swaps the whole app for the login panel.
  useEffect(() => {
    const onUnauthorized = () => setLoginRequired(true);
    window.addEventListener(UNAUTHORIZED_EVENT, onUnauthorized);
    return () => window.removeEventListener(UNAUTHORIZED_EVENT, onUnauthorized);
  }, []);

  return (
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <LocaleContext.Provider value={{ locale, setLocale, t }}>
        <ThemeModeContext.Provider value={{ mode, resolved, setMode }}>
          <AuthContext.Provider value={auth}>
            <HashRouter>
              {loginRequired ? (
                <LoginPanel />
              ) : (
                <Routes>
                  <Route path="/" element={<ContactListPage />} />
                  <Route path="/contacts/new" element={<ContactEditPage />} />
                  <Route path="/contacts/:id" element={<ContactEditPage />} />
                  <Route path="/events" element={<EventsPage />} />
                  <Route path="/tokens" element={<TokensPage />} />
                  <Route path="*" element={<Navigate to="/" replace />} />
                </Routes>
              )}
            </HashRouter>
          </AuthContext.Provider>
        </ThemeModeContext.Provider>
      </LocaleContext.Provider>
    </ThemeProvider>
  );
}

/** Full-screen centered info panel; login happens only on user click. */
function LoginPanel() {
  const { t } = useLocaleState();
  return (
    <Box
      sx={{
        minHeight: "100vh",
        display: "flex",
        alignItems: "center",
        justifyContent: "center",
      }}
    >
      <Paper elevation={3} sx={{ px: 5, py: 4, textAlign: "center" }}>
        <Typography variant="h5" component="h1" gutterBottom>
          {t("login.required")}
        </Typography>
        <Button component="a" href="/auth/login" variant="contained" size="large">
          {t("login.login")}
        </Button>
      </Paper>
    </Box>
  );
}
