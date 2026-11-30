import { useState } from "react";
import { IconButton, ListItemIcon, Menu, MenuItem, Tooltip } from "@mui/material";
import LanguageIcon from "@mui/icons-material/Language";
import CheckIcon from "@mui/icons-material/Check";
import { useLocaleState, type Locale } from "./i18n";

const OPTIONS: { value: Locale; label: string }[] = [
  { value: "ru", label: "Русский" },
  { value: "en", label: "English" },
];

/** App-bar language selector with a checkmark on the active locale. */
export default function LanguageSwitch() {
  const { locale, setLocale, t } = useLocaleState();
  const [anchorEl, setAnchorEl] = useState<HTMLElement | null>(null);

  return (
    <>
      <Tooltip title={t("language.tooltip")}>
        <IconButton
          color="inherit"
          aria-label={t("language.aria")}
          onClick={(e) => setAnchorEl(e.currentTarget)}
        >
          <LanguageIcon />
        </IconButton>
      </Tooltip>
      <Menu anchorEl={anchorEl} open={anchorEl !== null} onClose={() => setAnchorEl(null)}>
        {OPTIONS.map((opt) => (
          <MenuItem
            key={opt.value}
            selected={opt.value === locale}
            onClick={() => {
              setLocale(opt.value);
              setAnchorEl(null);
            }}
          >
            {opt.value === locale && (
              <ListItemIcon>
                <CheckIcon fontSize="small" />
              </ListItemIcon>
            )}
            {opt.label}
          </MenuItem>
        ))}
      </Menu>
    </>
  );
}
