import { useEffect, useState } from "react";
import Avatar from "@mui/material/Avatar";
import { initials } from "./format";

interface ContactAvatarProps {
  id: string;
  name: string;
  hasPhoto: boolean;
  size?: number;
}
/**
 * Avatar with photo loaded from /api/contacts/{id}/photo and a
 * colored-initials circle as fallback (or while loading).
 */
export default function ContactAvatar({ id, name, hasPhoto, size = 40 }: ContactAvatarProps) {
  const [src, setSrc] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    const objectUrl = `/api/contacts/${encodeURIComponent(id)}/photo`;
    if (!hasPhoto) {
      setSrc(null);
      return;
    }
    setSrc(objectUrl);
    setFailed(false);
  }, [id, hasPhoto]);

  if (!hasPhoto || failed) {
    return (
      <Avatar
        sx={{
          width: size,
          height: size,
          fontSize: size * 0.4,
          bgcolor: avatarColor(id),
        }}
      >
        {initials(name)}
      </Avatar>
    );
  }

  return (
    <Avatar
      sx={{ width: size, height: size }}
      src={src ?? undefined}
      imgProps={{
        loading: "lazy",
        onError: () => setFailed(true),
      }}
    >
      {initials(name)}
    </Avatar>
  );
}

function avatarColor(id: string): string {
  const palette = [
    "#f44336",
    "#e91e63",
    "#9c27b0",
    "#673ab7",
    "#3f51b5",
    "#2196f3",
    "#009688",
    "#4caf50",
    "#ff9800",
    "#795548",
  ];
  let hash = 0;
  for (let i = 0; i < id.length; i++) {
    hash = (hash * 31 + id.charCodeAt(i)) | 0;
  }
  return palette[Math.abs(hash) % palette.length]!;
}
