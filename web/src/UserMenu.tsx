import { useState } from "react";
import { IconButton, ListItemIcon, Menu, MenuItem, Tooltip } from "@mui/material";
import PersonIcon from "@mui/icons-material/Person";
import LogoutIcon from "@mui/icons-material/Logout";
import { useAuth } from "./auth";
import { useLocaleState } from "./i18n";

/**
 * App-bar user menu on the right side. Renders nothing when not
 * authenticated (e.g. local dev without auth, or status unknown).
 */
export default function UserMenu() {
  const auth = useAuth();
  const { t } = useLocaleState();
  const [anchorEl, setAnchorEl] = useState<HTMLElement | null>(null);

  if (auth?.authenticated !== true) return null;

  return (
    <>
      <Tooltip title={auth.name ?? ""}>
        <IconButton
          color="inherit"
          aria-label={auth.name ?? t("user.aria")}
          onClick={(e) => setAnchorEl(e.currentTarget)}
        >
          <PersonIcon />
        </IconButton>
      </Tooltip>
      <Menu anchorEl={anchorEl} open={anchorEl !== null} onClose={() => setAnchorEl(null)}>
        <MenuItem component="a" href="/auth/logout">
          <ListItemIcon>
            <LogoutIcon fontSize="small" />
          </ListItemIcon>
          {t("user.logout")}
        </MenuItem>
      </Menu>
    </>
  );
}
