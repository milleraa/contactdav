import { useEffect, useMemo, useRef, useState } from "react";
import { Link as RouterLink, useNavigate } from "react-router-dom";
import {
  Alert,
  AppBar,
  Box,
  Button,
  Chip,
  CircularProgress,
  Container,
  IconButton,
  List,
  ListItem,
  ListItemAvatar,
  ListItemButton,
  ListItemText,
  Stack,
  TextField,
  Toolbar,
  Typography,
} from "@mui/material";
import EventIcon from "@mui/icons-material/Event";
import VpnKeyIcon from "@mui/icons-material/VpnKey";
import AddIcon from "@mui/icons-material/Add";
import SearchIcon from "@mui/icons-material/Search";
import ContactAvatar from "../api/Avatar";
import LanguageSwitch from "../LanguageSwitch";
import ThemeToggle from "../ThemeToggle";
import UserMenu from "../UserMenu";
import { listContacts, type ContactSummary } from "../api/client";
import { formatDate, ageOn } from "../api/format";
import { useLocaleState, type Locale, type TranslateFn } from "../i18n";

export default function ContactListPage() {
  const [search, setSearch] = useState("");
  const [debouncedQ, setDebouncedQ] = useState("");
  const [contacts, setContacts] = useState<ContactSummary[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const navigate = useNavigate();
  const today = useMemo(() => new Date(), []);
  const { t, locale } = useLocaleState();

  // Debounce search input by 300ms.
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);
  useEffect(() => {
    if (timer.current) clearTimeout(timer.current);
    timer.current = setTimeout(() => setDebouncedQ(search), 300);
    return () => {
      if (timer.current) clearTimeout(timer.current);
    };
  }, [search]);

  useEffect(() => {
    let cancelled = false;
    listContacts(debouncedQ)
      .then((items) => {
        if (!cancelled) {
          setContacts(items);
          setError(null);
        }
      })
      .catch((e: unknown) => {
        if (!cancelled) setError(e instanceof Error ? e.message : t("common.loadError"));
      });
    return () => {
      cancelled = true;
    };
  }, [debouncedQ]);

  return (
    <Box>
      <AppBar position="sticky">
        <Toolbar>
          <Typography variant="h6" component="div" sx={{ flexGrow: 1 }}>
            {t("app.title")}
          </Typography>
          <IconButton color="inherit" aria-label={t("nav.dates")} onClick={() => navigate("/events")}>
            <EventIcon />
          </IconButton>
          <IconButton color="inherit" aria-label={t("nav.tokens")} onClick={() => navigate("/tokens")}>
            <VpnKeyIcon />
          </IconButton>
          <LanguageSwitch />
          <ThemeToggle />
          <UserMenu />
        </Toolbar>
      </AppBar>
      <Container maxWidth="md" sx={{ py: 2 }}>
        <Stack spacing={2}>
          <TextField
            label={t("contacts.search")}
            variant="outlined"
            fullWidth
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            slotProps={{
              input: {
                startAdornment: <SearchIcon sx={{ mr: 1, color: "text.secondary" }} />,
              },
            }}
          />
          {error && <Alert severity="error">{error}</Alert>}
          {contacts === null && !error && (
            <Box sx={{ display: "flex", justifyContent: "center", py: 4 }}>
              <CircularProgress />
            </Box>
          )}
          {contacts !== null && contacts.length === 0 && (
            <Typography color="text.secondary" sx={{ textAlign: "center", py: 4 }}>
              {debouncedQ ? t("contacts.notFound") : t("contacts.empty")}
            </Typography>
          )}
          {contacts !== null && contacts.length > 0 && (
            <List>
              {contacts.map((c) => (
                <ListItem key={c.id} disablePadding divider>
                  <ListItemButton component={RouterLink} to={`/contacts/${encodeURIComponent(c.id)}`}>
                    <ListItemAvatar>
                      <ContactAvatar id={c.id} name={c.displayName} hasPhoto={c.hasPhoto} />
                    </ListItemAvatar>
                    <ListItemText
                      slotProps={{ secondary: { component: "span" } }}
                      primary={c.displayName}
                      secondary={
                        <Stack
                          direction="row"
                          spacing={1}
                          component="span"
                          sx={{ alignItems: "center", flexWrap: "wrap" }}
                        >
                          <span>{c.phones.length > 0 ? c.phones[0]!.value : c.organization ?? ""}</span>
                          {firstAnniversary(c) && (
                            <Chip
                              size="small"
                              component="span"
                              label={birthdayChipLabel(firstAnniversary(c)!, today, t, locale)}
                            />
                          )}
                        </Stack>
                      }
                    />
                  </ListItemButton>
                </ListItem>
              ))}
            </List>
          )}
        </Stack>
      </Container>
      <Button
        variant="contained"
        color="primary"
        startIcon={<AddIcon />}
        onClick={() => navigate("/contacts/new")}
        sx={{ position: "fixed", bottom: 24, right: 24 }}
      >
        {t("contacts.new")}
      </Button>
    </Box>
  );
}

function firstAnniversary(c: ContactSummary) {
  return c.dates.find((d) => d.kind === "birthday" || d.kind === "anniversary");
}

function birthdayChipLabel(
  d: { kind: string; label: string | null; date: { year: number | null; month: number; day: number } },
  today: Date,
  t: TranslateFn,
  locale: Locale,
): string {
  const base = formatDate(d.date.month, d.date.day, null, locale);
  if (d.kind === "birthday" && d.date.year !== null) {
    const age = ageOn(d.date.year, d.date.month, d.date.day, today);
    return `${base} ${t("contacts.ageYears", { age })}`;
  }
  return base;
}
