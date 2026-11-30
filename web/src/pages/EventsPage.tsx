import { useEffect, useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import {
  Alert,
  AppBar,
  Box,
  Chip,
  Container,
  IconButton,
  List,
  ListItem,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  Toolbar,
  Typography,
} from "@mui/material";
import ArrowBackIcon from "@mui/icons-material/ArrowBack";
import LanguageSwitch from "../LanguageSwitch";
import ThemeToggle from "../ThemeToggle";
import UserMenu from "../UserMenu";
import { listContacts, listEvents, type ContactEvent, type ContactSummary } from "../api/client";
import { formatDate, kindLabel, kindEmoji, monthName } from "../api/format";
import { useLocaleState } from "../i18n";

interface GroupedEvent extends ContactEvent {
  birthYear: number | null;
}

export default function EventsPage() {
  const [events, setEvents] = useState<ContactEvent[] | null>(null);
  const [contacts, setContacts] = useState<ContactSummary[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const navigate = useNavigate();
  const { t, locale } = useLocaleState();

  useEffect(() => {
    let cancelled = false;
    const from = new Date();
    const to = new Date();
    to.setDate(to.getDate() + 90);
    Promise.all([listEvents(from, to), listContacts()])
      .then(([evts, cs]) => {
        if (!cancelled) {
          setEvents(evts);
          setContacts(cs);
          setError(null);
        }
      })
      .catch((e: unknown) => {
        if (!cancelled) setError(e instanceof Error ? e.message : t("common.loadError"));
      });
    return () => {
      cancelled = true;
    };
  }, []);

  // Events only carry the upcoming occurrence date; to show the age a person
  // turns we look up the original birthday year from the contact record.
  const birthYearByContact = useMemo(() => {
    const map = new Map<string, number | null>();
    if (contacts) {
      for (const c of contacts) {
        const bday = c.dates.find((d) => d.kind === "birthday");
        if (bday) map.set(c.id, bday.date.year);
      }
    }
    return map;
  }, [contacts]);

  const groups = useMemo(() => {
    const byMonth = new Map<string, GroupedEvent[]>();
    if (events) {
      for (const ev of events) {
        const key = ev.date.slice(0, 7); // YYYY-MM
        const grouped: GroupedEvent = {
          ...ev,
          birthYear: birthYearByContact.get(ev.contactId) ?? null,
        };
        const list = byMonth.get(key);
        if (list) list.push(grouped);
        else byMonth.set(key, [grouped]);
      }
    }
    return [...byMonth.entries()].sort(([a], [b]) => a.localeCompare(b));
  }, [events, birthYearByContact]);

  return (
    <Box>
      <AppBar position="sticky">
        <Toolbar>
          <IconButton color="inherit" aria-label={t("common.back")} onClick={() => navigate("/")}>
            <ArrowBackIcon />
          </IconButton>
          <Typography variant="h6" component="div">
            {t("events.title")}
          </Typography>
          <Box sx={{ flexGrow: 1 }} />
          <LanguageSwitch />
          <ThemeToggle />
          <UserMenu />
        </Toolbar>
      </AppBar>
      <Container maxWidth="md" sx={{ py: 2 }}>
        {error && <Alert severity="error">{error}</Alert>}
        {!error && events === null && (
          <Typography color="text.secondary" sx={{ py: 4, textAlign: "center" }}>
            {t("common.loading")}
          </Typography>
        )}
        {events !== null && events.length === 0 && (
          <Typography color="text.secondary" sx={{ py: 4, textAlign: "center" }}>
            {t("events.empty")}
          </Typography>
        )}
        {groups.map(([monthKey, items]) => {
          const [year, month] = monthKey.split("-").map(Number);
          return (
            <Box key={monthKey} sx={{ mb: 2 }}>
              <Typography variant="subtitle1" sx={{ fontWeight: "bold", mt: 2 }}>
                {monthName(month ?? 1, locale)} {year}
              </Typography>
              <List>
                {items.map((ev) => {
                  const [y, m, d] = ev.date.split("-").map(Number);
                  const eventYear = y ?? null;
                  const turnsAge =
                    ev.kind === "birthday" && ev.birthYear !== null && eventYear !== null
                      ? eventYear - ev.birthYear
                      : null;
                  return (
                    <ListItem key={`${ev.contactId}-${ev.date}-${ev.kind}`} disablePadding>
                      <ListItemButton
                        onClick={() => navigate(`/contacts/${encodeURIComponent(ev.contactId)}`)}
                      >
                        <ListItemIcon sx={{ fontSize: 24, minWidth: 40 }}>
                          {kindEmoji(ev.kind)}
                        </ListItemIcon>
                        <ListItemText
                          primary={ev.contactName}
                          secondary={
                            <Box
                            component="span"
                            sx={{ display: "inline-flex", gap: 1, alignItems: "center", flexWrap: "wrap" }}
                          >
                              <span>{formatDate(m ?? 1, d ?? 1, eventYear, locale)}</span>
                              {turnsAge !== null && <span>{t("events.turns", { age: turnsAge })}</span>}
                            </Box>
                          }
                        />
                        <Chip size="small" label={kindLabel(ev.kind, ev.label, locale)} />
                      </ListItemButton>
                    </ListItem>
                  );
                })}
              </List>
            </Box>
          );
        })}
      </Container>
    </Box>
  );
}
