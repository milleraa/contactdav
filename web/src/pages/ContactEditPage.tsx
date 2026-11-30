import { useEffect, useRef, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import {
  Alert,
  AppBar,
  Box,
  Button,
  Checkbox,
  Container,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  Divider,
  FormControlLabel,
  IconButton,
  MenuItem,
  Stack,
  TextField,
  Toolbar,
  Typography,
  useMediaQuery,
} from "@mui/material";
import ArrowBackIcon from "@mui/icons-material/ArrowBack";
import AddIcon from "@mui/icons-material/Add";
import DeleteIcon from "@mui/icons-material/Delete";
import ContactAvatar from "../api/Avatar";
import LanguageSwitch from "../LanguageSwitch";
import ThemeToggle from "../ThemeToggle";
import UserMenu from "../UserMenu";
import {
  ApiError,
  createContact,
  deleteContact,
  getContact,
  updateContact,
  type ContactSummary,
  type DateKind,
  type PhoneLabel,
} from "../api/client";
import { useLocaleState, type TranslateFn } from "../i18n";

function phoneOptions(t: TranslateFn): { value: PhoneLabel; label: string }[] {
  return (["mobile", "home", "work", "other"] as const).map((value) => ({
    value,
    label: t(`phoneLabel.${value}`),
  }));
}

function dateKindOptions(t: TranslateFn): { value: DateKind; label: string }[] {
  return (["birthday", "anniversary", "custom"] as const).map((value) => ({
    value,
    label: t(`dateKind.${value}`),
  }));
}

interface EntryRow {
  label: PhoneLabel;
  value: string;
}

interface DateRow {
  kind: DateKind;
  label: string;
  year: number | null;
  month: number;
  day: number;
}

type PhotoAction = { type: "none" } | { type: "upload"; dataUrl: string } | { type: "remove" };

const emptyContact: Omit<ContactSummary, "id" | "uid" | "etag"> = {
  displayName: "",
  givenName: "",
  familyName: "",
  organization: "",
  phones: [],
  emails: [],
  dates: [],
  hasPhoto: false,
};

function num(v: string): number | null {
  if (v.trim() === "") return null;
  const n = Number(v);
  return Number.isFinite(n) ? n : null;
}

export default function ContactEditPage() {
  const { id } = useParams<{ id: string }>();
  const isNew = id === undefined || id === "new";
  const navigate = useNavigate();

  const [contact, setContact] = useState<ContactSummary | null>(isNew ? { id: "", uid: "", etag: "", ...emptyContact } : null);
  const [phones, setPhones] = useState<EntryRow[]>([]);
  const [emails, setEmails] = useState<EntryRow[]>([]);
  const [dates, setDates] = useState<DateRow[]>([]);
  const [loading, setLoading] = useState(!isNew);
  const [error, setError] = useState<string | null>(null);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [photoAction, setPhotoAction] = useState<PhotoAction>({ type: "none" });
  const fileInput = useRef<HTMLInputElement | null>(null);
  const { t } = useLocaleState();
  // Wide screens keep the action buttons at the end of the form; on narrow
  // screens they move to a sticky bottom bar so they stay reachable.
  const isWide = useMediaQuery("(min-width:600px)");

  useEffect(() => {
    if (isNew) return;
    let cancelled = false;
    setLoading(true);
    getContact(id!)
      .then((c) => {
        if (cancelled) return;
        setContact(c);
        setPhones(c.phones.map((p) => ({ label: p.label, value: p.value })));
        setEmails(c.emails.map((e) => ({ label: e.label, value: e.value })));
        setDates(
          c.dates.map((d) => ({
            kind: d.kind,
            label: d.label ?? "",
            year: d.date.year,
            month: d.date.month,
            day: d.date.day,
          })),
        );
        setPhotoAction({ type: "none" });
        setError(null);
        setLoading(false);
      })
      .catch((e: unknown) => {
        if (cancelled) return;
        setError(e instanceof Error ? e.message : t("common.loadError"));
        setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [id, isNew]);

  const setField = (field: "displayName" | "givenName" | "familyName" | "organization", value: string) => {
    setContact((prev) => (prev ? { ...prev, [field]: value } : prev));
  };

  const previewSrc =
    photoAction.type === "upload" ? photoAction.dataUrl : null;
  const showStoredPhoto = contact?.hasPhoto === true && photoAction.type === "none";

  async function onPickPhoto(file: File | undefined) {
    if (!file) return;
    try {
      const dataUrl = await fileToJpegDataUrl(file, 1024);
      setPhotoAction({ type: "upload", dataUrl });
      setSaveError(null);
    } catch {
      setSaveError(t("contact.edit.photo.readError"));
    }
  }

  async function handleSave() {
    if (!contact) return;
    if (contact.displayName.trim() === "") {
      setSaveError(t("contact.edit.validation.displayName"));
      return;
    }
    const dateErrors = dates.some((d) => d.month < 1 || d.month > 12 || d.day < 1 || d.day > 31);
    if (dateErrors) {
      setSaveError(t("contact.edit.validation.dates"));
      return;
    }
    setSaving(true);
    setSaveError(null);
    try {
      const body = {
        displayName: contact.displayName.trim(),
        givenName: contact.givenName?.trim() || null,
        familyName: contact.familyName?.trim() || null,
        organization: contact.organization?.trim() || null,
        phones: phones
          .filter((p) => p.value.trim() !== "")
          .map((p) => ({ label: p.label, value: p.value.trim() })),
        emails: emails
          .filter((e) => e.value.trim() !== "")
          .map((e) => ({ label: e.label, value: e.value.trim() })),
        dates: dates.map((d) => ({
          kind: d.kind,
          label: d.kind === "custom" ? d.label.trim() || t("dateKind.custom") : null,
          date: { year: d.year, month: d.month, day: d.day },
        })),
        photo: photoAction.type === "upload" ? photoAction.dataUrl : photoAction.type === "remove" ? "" : undefined,
      };
      const saved = isNew
        ? await createContact(body)
        : await updateContact(id!, body, contact.etag);
      if (isNew) {
        navigate(`/contacts/${encodeURIComponent(saved.id)}`, { replace: true });
      } else {
        const fresh = saved;
        setContact(fresh);
        setPhones(fresh.phones.map((p) => ({ label: p.label, value: p.value })));
        setEmails(fresh.emails.map((e) => ({ label: e.label, value: e.value })));
        setDates(
          fresh.dates.map((d) => ({
            kind: d.kind,
            label: d.label ?? "",
            year: d.date.year,
            month: d.date.month,
            day: d.date.day,
          })),
        );
        setPhotoAction({ type: "none" });
      }
    } catch (e: unknown) {
      setSaveError(editError(e, t, "contact.edit.saveError"));
    } finally {
      setSaving(false);
    }
  }

  async function handleDelete() {
    if (isNew || !contact) return;
    setConfirmDelete(false);
    try {
      await deleteContact(id!, contact.etag);
      navigate("/", { replace: true });
    } catch (e: unknown) {
      setSaveError(editError(e, t, "contact.edit.deleteError"));
    }
  }

  if (loading) {
    return (
      <Box>
        <AppBar position="sticky">
          <Toolbar>
            <IconButton color="inherit" aria-label={t("common.back")} onClick={() => navigate(-1)}>
              <ArrowBackIcon />
            </IconButton>
            <Box sx={{ flexGrow: 1 }} />
            <LanguageSwitch />
            <ThemeToggle />
            <UserMenu />
          </Toolbar>
        </AppBar>
        <Container maxWidth="md" sx={{ py: 4 }}>
          <Typography color="text.secondary">{t("common.loading")}</Typography>
        </Container>
      </Box>
    );
  }

  if (error || !contact) {
    return (
      <Box>
        <AppBar position="sticky">
          <Toolbar>
            <IconButton color="inherit" aria-label={t("common.back")} onClick={() => navigate("/")}>
              <ArrowBackIcon />
            </IconButton>
            <Box sx={{ flexGrow: 1 }} />
            <LanguageSwitch />
            <ThemeToggle />
            <UserMenu />
          </Toolbar>
        </AppBar>
        <Container maxWidth="md" sx={{ py: 4 }}>
          <Alert severity="error">{error ?? t("contact.edit.notFound")}</Alert>
        </Container>
      </Box>
    );
  }

  return (
    <Box>
      <AppBar position="sticky">
        <Toolbar>
          <IconButton color="inherit" aria-label={t("common.back")} onClick={() => navigate(-1)}>
            <ArrowBackIcon />
          </IconButton>
          <Typography variant="h6" component="div">
            {isNew ? t("contact.edit.newTitle") : contact.displayName}
          </Typography>
          <Box sx={{ flexGrow: 1 }} />
          <LanguageSwitch />
          <ThemeToggle />
          <UserMenu />
        </Toolbar>
      </AppBar>
      <Container maxWidth="md" sx={{ py: 2 }}>
        <Stack spacing={3} sx={{ pb: isWide ? 0 : 10 }}>
          {saveError && <Alert severity="error">{saveError}</Alert>}

          <Stack direction="row" spacing={2} sx={{ alignItems: "center" }}>
            {previewSrc ? (
              <Box
                component="img"
                src={previewSrc}
                alt={t("contact.edit.photo.preview")}
                sx={{ width: 72, height: 72, borderRadius: "50%", objectFit: "cover" }}
              />
            ) : (
              <ContactAvatar
                id={contact.id || "new"}
                name={contact.displayName || "?"}
                hasPhoto={showStoredPhoto}
                size={72}
              />
            )}
            <Stack direction={{ xs: "column", sm: "row" }} spacing={1}>
              <Button variant="outlined" component="label">
                {t("contact.edit.photo.upload")}
                <input
                  ref={fileInput}
                  type="file"
                  accept="image/*"
                  hidden
                  onChange={(e) => onPickPhoto(e.target.files?.[0])}
                />
              </Button>
              <Button
                variant="outlined"
                color="error"
                disabled={photoAction.type === "none" && !showStoredPhoto}
                onClick={() => {
                  setPhotoAction({ type: "remove" });
                  if (fileInput.current) fileInput.current.value = "";
                }}
              >
                {t("contact.edit.photo.remove")}
              </Button>
            </Stack>
          </Stack>

          <TextField
            label={t("contact.edit.displayName")}
            value={contact.displayName}
            onChange={(e) => setField("displayName", e.target.value)}
            fullWidth
            required
          />
          <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
            <TextField
              label={t("contact.edit.givenName")}
              value={contact.givenName ?? ""}
              onChange={(e) => setField("givenName", e.target.value)}
              fullWidth
            />
            <TextField
              label={t("contact.edit.familyName")}
              value={contact.familyName ?? ""}
              onChange={(e) => setField("familyName", e.target.value)}
              fullWidth
            />
          </Stack>
          <TextField
            label={t("contact.edit.organization")}
            value={contact.organization ?? ""}
            onChange={(e) => setField("organization", e.target.value)}
            fullWidth
          />

          <Divider />
          <EntryEditor
            title={t("phones.title")}
            rows={phones}
            onChange={setPhones}
            placeholder="+7 900 123-45-67"
          />

          <Divider />
          <EntryEditor
            title={t("emails.title")}
            rows={emails}
            onChange={setEmails}
            placeholder="ivan@example.com"
          />

          <Divider />
          <DatesEditor title={t("dates.sectionTitle")} rows={dates} onChange={setDates} />

          {isWide && (
            <Stack direction={{ xs: "column", sm: "row" }} spacing={2} sx={{ pb: 6 }}>
              <Button variant="contained" onClick={handleSave} disabled={saving}>
                {saving ? t("common.saving") : t("common.save")}
              </Button>
              {!isNew && (
                <Button variant="outlined" color="error" onClick={() => setConfirmDelete(true)}>
                  {t("contact.edit.delete")}
                </Button>
              )}
            </Stack>
          )}
        </Stack>
      </Container>

      {/* Sticky bottom action bar for narrow screens; keeps the button texts
          (Save / Delete contact) the e2e suite relies on. */}
      {!isWide && (
        <AppBar
          position="fixed"
          sx={{ top: "auto", bottom: 0, bgcolor: "background.paper", color: "text.primary" }}
        >
          <Toolbar sx={{ gap: 1 }}>
            {!isNew && (
              <Button variant="outlined" color="error" onClick={() => setConfirmDelete(true)}>
                {t("contact.edit.delete")}
              </Button>
            )}
            <Box sx={{ flexGrow: 1 }} />
            <Button variant="contained" onClick={handleSave} disabled={saving}>
              {saving ? t("common.saving") : t("common.save")}
            </Button>
          </Toolbar>
        </AppBar>
      )}

      <Dialog open={confirmDelete} onClose={() => setConfirmDelete(false)}>
        <DialogTitle>{t("contact.edit.deleteTitle")}</DialogTitle>
        <DialogContent>
          <DialogContentText>
            {t("contact.edit.deleteText", { name: contact.displayName })}
          </DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirmDelete(false)}>{t("common.cancel")}</Button>
          <Button color="error" variant="contained" onClick={handleDelete}>
            {t("common.delete")}
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function editError(error: unknown, t: TranslateFn, fallback: string): string {
  if (error instanceof ApiError && error.status === 412) return t("contact.edit.conflict");
  return error instanceof Error ? error.message : t(fallback);
}

const typedRowLayout = {
  display: "grid",
  gridTemplateColumns: { xs: "minmax(0, 1fr) auto", sm: "180px minmax(0, 1fr) auto" },
  gridTemplateAreas: { xs: '"type type" "value remove"', sm: '"type value remove"' },
  alignItems: "center",
  columnGap: 1,
  rowGap: 2,
} as const;

function EntryEditor({
  title,
  rows,
  onChange,
  placeholder,
}: {
  title: string;
  rows: EntryRow[];
  onChange: (rows: EntryRow[]) => void;
  placeholder?: string;
}) {
  const { t } = useLocaleState();
  const menuItems = phoneOptions(t);
  return (
    <Box>
      <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "center", mb: 1 }}>
        <Typography variant="subtitle1">{title}</Typography>
        <Button
          startIcon={<AddIcon />}
          onClick={() => onChange([...rows, { label: "mobile", value: "" }])}
        >
          {t("common.add")}
        </Button>
      </Stack>
      {rows.length === 0 && (
        <Typography color="text.secondary" sx={{ mb: 1 }}>
          {t("entry.empty")}
        </Typography>
      )}
      <Stack spacing={2}>
        {rows.map((row, i) => (
          <Box key={i} sx={typedRowLayout}>
            <TextField
              select
              label={t("common.type")}
              value={row.label}
              onChange={(e) => {
                const copy = [...rows];
                copy[i] = { ...row, label: e.target.value as PhoneLabel };
                onChange(copy);
              }}
              sx={{ gridArea: "type" }}
            >
              {menuItems.map((m) => (
                <MenuItem key={m.value} value={m.value}>
                  {m.label}
                </MenuItem>
              ))}
            </TextField>
            <TextField
              label={title}
              placeholder={placeholder}
              value={row.value}
              onChange={(e) => {
                const copy = [...rows];
                copy[i] = { ...row, value: e.target.value };
                onChange(copy);
              }}
              fullWidth
              sx={{ gridArea: "value" }}
            />
            <IconButton
              aria-label={t("common.delete")}
              onClick={() => onChange(rows.filter((_, j) => j !== i))}
              sx={{ gridArea: "remove" }}
            >
              <DeleteIcon />
            </IconButton>
          </Box>
        ))}
      </Stack>
    </Box>
  );
}

function DatesEditor({
  title,
  rows,
  onChange,
}: {
  title: string;
  rows: DateRow[];
  onChange: (rows: DateRow[]) => void;
}) {
  const { t } = useLocaleState();
  const kindOptions = dateKindOptions(t);
  return (
    <Box>
      <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "center", mb: 1 }}>
        <Typography variant="subtitle1">{title}</Typography>
        <Button
          startIcon={<AddIcon />}
          onClick={() => onChange([...rows, { kind: "birthday", label: "", year: null, month: 1, day: 1 }])}
        >
          {t("common.add")}
        </Button>
      </Stack>
      {rows.length === 0 && (
        <Typography color="text.secondary" sx={{ mb: 1 }}>
          {t("entry.empty")}
        </Typography>
      )}
      <Stack spacing={2}>
        {rows.map((row, i) => {
          const yearUnknown = row.year === null;
          return (
            <Stack key={i} spacing={2} sx={{ borderBottom: 1, borderColor: "divider", pb: 2 }}>
              <Box sx={row.kind === "custom" ? typedRowLayout : {
                ...typedRowLayout,
                gridTemplateAreas: { xs: '"type remove"', sm: '"type . remove"' },
              }}>
                <TextField
                  select
                  label={t("common.type")}
                  value={row.kind}
                  onChange={(e) => {
                    const copy = [...rows];
                    copy[i] = { ...row, kind: e.target.value as DateKind };
                    onChange(copy);
                  }}
                  sx={{ gridArea: "type" }}
                >
                  {kindOptions.map((k) => (
                    <MenuItem key={k.value} value={k.value}>
                      {k.label}
                    </MenuItem>
                  ))}
                </TextField>
                {row.kind === "custom" && (
                  <TextField
                    label={t("field.customLabel")}
                    value={row.label}
                    onChange={(e) => {
                      const copy = [...rows];
                      copy[i] = { ...row, label: e.target.value };
                      onChange(copy);
                    }}
                    fullWidth
                    sx={{ gridArea: "value" }}
                  />
                )}
                <IconButton
                  aria-label={t("common.delete")}
                  onClick={() => onChange(rows.filter((_, j) => j !== i))}
                  sx={{ gridArea: "remove" }}
                >
                  <DeleteIcon />
                </IconButton>
              </Box>
              <Stack direction={{ xs: "column", sm: "row" }} useFlexGap spacing={2}
                sx={{ alignItems: { xs: "stretch", sm: "center" }, flexWrap: "wrap" }}>
                <TextField
                  label={t("field.day")}
                  type="number"
                  slotProps={{ htmlInput: { min: 1, max: 31 } }}
                  value={row.day}
                  onChange={(e) => {
                    const copy = [...rows];
                    copy[i] = { ...row, day: num(e.target.value) ?? 0 };
                    onChange(copy);
                  }}
                  sx={{ width: 100 }}
                />
                <TextField
                  label={t("field.month")}
                  type="number"
                  slotProps={{ htmlInput: { min: 1, max: 12 } }}
                  value={row.month}
                  onChange={(e) => {
                    const copy = [...rows];
                    copy[i] = { ...row, month: num(e.target.value) ?? 0 };
                    onChange(copy);
                  }}
                  sx={{ width: 100 }}
                />
                <TextField
                  label={t("field.year")}
                  type="number"
                  slotProps={{ htmlInput: { min: 1900, max: 2100 } }}
                  value={yearUnknown ? "" : (row.year ?? "")}
                  disabled={yearUnknown}
                  onChange={(e) => {
                    const copy = [...rows];
                    copy[i] = { ...row, year: num(e.target.value) };
                    onChange(copy);
                  }}
                  sx={{ width: 120 }}
                />
                <FormControlLabel
                  control={
                    <Checkbox
                      checked={yearUnknown}
                      onChange={(e) => {
                        const copy = [...rows];
                        copy[i] = { ...row, year: e.target.checked ? null : new Date().getFullYear() };
                        onChange(copy);
                      }}
                    />
                  }
                  label={t("field.yearUnknown")}
                />
              </Stack>
            </Stack>
          );
        })}
      </Stack>
    </Box>
  );
}

/**
 * Read an image file and return a JPEG data URL, resizing so the longest
 * side is at most `maxSize` px (keeps the upload payload sane).
 */
async function fileToJpegDataUrl(file: File, maxSize: number): Promise<string> {
  const dataUrl = await new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(reader.result as string);
    reader.onerror = () => reject(new Error("Could not read the file"));
    reader.readAsDataURL(file);
  });
  const img = await new Promise<HTMLImageElement>((resolve, reject) => {
    const image = new Image();
    image.onload = () => resolve(image);
    image.onerror = () => reject(new Error("Invalid image"));
    image.src = dataUrl;
  });
  const scale = Math.min(1, maxSize / Math.max(img.width, img.height));
  if (scale === 1 && file.type === "image/jpeg") return dataUrl;
  const canvas = document.createElement("canvas");
  canvas.width = Math.max(1, Math.round(img.width * scale));
  canvas.height = Math.max(1, Math.round(img.height * scale));
  const ctx = canvas.getContext("2d");
  if (!ctx) return dataUrl;
  ctx.drawImage(img, 0, 0, canvas.width, canvas.height);
  return canvas.toDataURL("image/jpeg", 0.9);
}
