import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import {
  Alert,
  AppBar,
  Box,
  Button,
  Container,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  IconButton,
  List,
  ListItem,
  ListItemText,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Toolbar,
  Typography,
  useMediaQuery,
} from "@mui/material";
import ArrowBackIcon from "@mui/icons-material/ArrowBack";
import AddIcon from "@mui/icons-material/Add";
import ContentCopyIcon from "@mui/icons-material/ContentCopy";
import DeleteIcon from "@mui/icons-material/Delete";
import LanguageSwitch from "../LanguageSwitch";
import ThemeToggle from "../ThemeToggle";
import UserMenu from "../UserMenu";
import {
  createToken,
  deleteToken,
  listTokens,
  type AppToken,
  type AppTokenCreated,
} from "../api/client";
import { formatDateTime } from "../api/format";
import { useLocaleState } from "../i18n";

export default function TokensPage() {
  const [tokens, setTokens] = useState<AppToken[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [deleteId, setDeleteId] = useState<string | null>(null);
  const [createOpen, setCreateOpen] = useState(false);
  const [newName, setNewName] = useState("");
  const [creating, setCreating] = useState(false);
  const [created, setCreated] = useState<AppTokenCreated | null>(null);
  const navigate = useNavigate();
  const { t, locale } = useLocaleState();
  // Wide screens (>= md) keep the table; narrow screens get a card list.
  const isWide = useMediaQuery("(min-width:900px)");

  useEffect(() => {
    let cancelled = false;
    listTokens()
      .then((items) => {
        if (!cancelled) {
          setTokens(items);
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

  async function handleCreate() {
    const name = newName.trim();
    if (name === "") return;
    setCreating(true);
    try {
      const token = await createToken(name);
      setCreateOpen(false);
      setNewName("");
      setCreated(token);
      setError(null);
      // Refresh the list so the new token shows up with its prefix.
      try {
        setTokens(await listTokens());
      } catch {
        // keep the previously loaded list
      }
    } catch (e: unknown) {
      setError(e instanceof Error ? e.message : t("tokens.createError"));
    } finally {
      setCreating(false);
    }
  }

  async function handleDelete() {
    const id = deleteId;
    setDeleteId(null);
    if (id === null) return;
    try {
      await deleteToken(id);
      setTokens((prev) => (prev ? prev.filter((t) => t.id !== id) : prev));
      setError(null);
    } catch (e: unknown) {
      // E.g. 409 when deleting the last remaining token.
      setError(e instanceof Error ? e.message : t("tokens.deleteError"));
    }
  }

  const deleting = tokens?.find((t) => t.id === deleteId) ?? null;

  return (
    <Box>
      <AppBar position="sticky">
        <Toolbar>
          <IconButton color="inherit" aria-label={t("common.back")} onClick={() => navigate("/")}>
            <ArrowBackIcon />
          </IconButton>
          <Typography variant="h6" component="div">
            {t("tokens.title")}
          </Typography>
          <Box sx={{ flexGrow: 1 }} />
          <LanguageSwitch />
          <ThemeToggle />
          <UserMenu />
        </Toolbar>
      </AppBar>
      <Container maxWidth="md" sx={{ py: 2 }}>
        <Stack spacing={2}>
          {error && <Alert severity="error">{error}</Alert>}
          {tokens !== null && (
            <Button
              variant="contained"
              startIcon={<AddIcon />}
              onClick={() => setCreateOpen(true)}
              sx={{ alignSelf: "flex-start" }}
            >
              {t("tokens.create")}
            </Button>
          )}
          {tokens === null && !error && (
            <Typography color="text.secondary" sx={{ py: 4, textAlign: "center" }}>
              {t("common.loading")}
            </Typography>
          )}
          {tokens !== null && tokens.length === 0 && (
            <Typography color="text.secondary" sx={{ py: 4, textAlign: "center" }}>
              {t("tokens.empty")}
            </Typography>
          )}
          {tokens !== null && tokens.length > 0 && isWide && (
            <Table>
              <TableHead>
                <TableRow>
                  <TableCell>{t("tokens.name")}</TableCell>
                  <TableCell>{t("tokens.prefix")}</TableCell>
                  <TableCell>{t("tokens.createdAt")}</TableCell>
                  <TableCell>{t("tokens.lastUsed")}</TableCell>
                  <TableCell />
                </TableRow>
              </TableHead>
              <TableBody>
                {tokens.map((token) => (
                  <TableRow key={token.id}>
                    <TableCell>{token.name}</TableCell>
                    <TableCell sx={{ fontFamily: "monospace" }}>{token.prefix}</TableCell>
                    <TableCell>{formatDateTime(new Date(token.createdAt), locale)}</TableCell>
                    <TableCell>
                      {token.lastUsedAt === null
                        ? t("tokens.neverUsed")
                        : formatDateTime(new Date(token.lastUsedAt), locale)}
                    </TableCell>
                    <TableCell align="right">
                      <IconButton aria-label={t("common.delete")} onClick={() => setDeleteId(token.id)}>
                        <DeleteIcon />
                      </IconButton>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
          {tokens !== null && tokens.length > 0 && !isWide && (
            <List disablePadding>
              {tokens.map((token) => (
                <ListItem
                  key={token.id}
                  divider
                  secondaryAction={
                    <IconButton aria-label={t("common.delete")} edge="end" onClick={() => setDeleteId(token.id)}>
                      <DeleteIcon />
                    </IconButton>
                  }
                >
                  <ListItemText
                    slotProps={{ secondary: { component: "span" } }}
                    primary={token.name}
                    secondary={
                      <Stack component="span" spacing={0.5}>
                        <Box component="span" sx={{ fontFamily: "monospace" }}>
                          {token.prefix}
                        </Box>
                        <span>
                          {t("tokens.createdAtLabel")}{" "}
                          {formatDateTime(new Date(token.createdAt), locale)}
                        </span>
                        <span>
                          {token.lastUsedAt === null
                            ? t("tokens.neverUsed")
                            : `${t("tokens.usedLabel")} ${formatDateTime(new Date(token.lastUsedAt), locale)}`}
                        </span>
                      </Stack>
                    }
                  />
                </ListItem>
              ))}
            </List>
          )}
        </Stack>
      </Container>

      <Dialog open={deleteId !== null} onClose={() => setDeleteId(null)}>
        <DialogTitle>{t("tokens.deleteTitle")}</DialogTitle>
        <DialogContent>
          <DialogContentText>
            {deleting !== null ? t("tokens.deleteText", { name: deleting.name }) : ""}
          </DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setDeleteId(null)}>{t("common.cancel")}</Button>
          <Button color="error" variant="contained" onClick={handleDelete}>
            {t("common.delete")}
          </Button>
        </DialogActions>
      </Dialog>

      <Dialog open={createOpen} onClose={() => setCreateOpen(false)}>
        <DialogTitle>{t("tokens.create")}</DialogTitle>
        <DialogContent>
          <TextField
            label={t("tokens.name")}
            placeholder={t("tokens.placeholder")}
            value={newName}
            onChange={(e) => setNewName(e.target.value)}
            fullWidth
            sx={{ mt: 1 }}
          />
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setCreateOpen(false)}>{t("common.cancel")}</Button>
          <Button variant="contained" disabled={creating || newName.trim() === ""} onClick={handleCreate}>
            {creating ? t("tokens.creating") : t("common.create")}
          </Button>
        </DialogActions>
      </Dialog>

      <SecretDialog token={created} onClose={() => setCreated(null)} />
    </Box>
  );
}

/** Shows the one-time token secret; closes only on user click. */
function SecretDialog({ token, onClose }: { token: AppTokenCreated | null; onClose: () => void }) {
  const { t } = useLocaleState();
  return (
    <Dialog open={token !== null} onClose={onClose}>
      <DialogTitle>{t("tokens.secretTitle")}</DialogTitle>
      {token && (
        <DialogContent>
          <Alert severity="warning">{t("tokens.secretWarning")}</Alert>
          <Box
            component="pre"
            sx={{
              mt: 2,
              p: 1,
              fontFamily: "monospace",
              fontSize: "0.9rem",
              bgcolor: "grey.100",
              borderRadius: 1,
              overflowX: "auto",
              whiteSpace: "pre-wrap",
              wordBreak: "break-all",
            }}
          >
            {token.secret}
          </Box>
          <Stack direction="row" sx={{ justifyContent: "flex-end", mt: 1 }}>
            <CopyButton text={token.secret} />
          </Stack>
        </DialogContent>
      )}
      <DialogActions>
        <Button onClick={onClose}>{t("common.close")}</Button>
      </DialogActions>
    </Dialog>
  );
}

function CopyButton({ text }: { text: string }) {
  const { t } = useLocaleState();
  const [copied, setCopied] = useState(false);

  async function copy() {
    try {
      await navigator.clipboard.writeText(text);
      setCopied(true);
    } catch {
      // clipboard may be unavailable (insecure context); user can select manually
    }
  }

  return (
    <Button startIcon={<ContentCopyIcon />} onClick={copy}>
      {copied ? t("tokens.copied") : t("tokens.copy")}
    </Button>
  );
}
