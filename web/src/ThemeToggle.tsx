import { IconButton, Tooltip } from "@mui/material";
import LightModeIcon from "@mui/icons-material/LightMode";
import DarkModeIcon from "@mui/icons-material/DarkMode";
import BrightnessAutoIcon from "@mui/icons-material/BrightnessAuto";
import { useThemeModeState, type ThemeMode } from "./theme";
import { useLocaleState } from "./i18n";

const CYCLE: ThemeMode[] = ["light", "dark", "system"];

/** One-cycle app-bar button: light -> dark -> system -> light. */
export default function ThemeToggle() {
  const { mode, setMode } = useThemeModeState();
  const { t } = useLocaleState();
  const next = CYCLE[(CYCLE.indexOf(mode) + 1) % CYCLE.length] ?? "light";
  const icon =
    mode === "light" ? <LightModeIcon /> : mode === "dark" ? <DarkModeIcon /> : <BrightnessAutoIcon />;
  return (
    <Tooltip title={t(`theme.${mode}`)}>
      <IconButton color="inherit" aria-label={t("theme.aria")} onClick={() => setMode(next)}>
        {icon}
      </IconButton>
    </Tooltip>
  );
}
