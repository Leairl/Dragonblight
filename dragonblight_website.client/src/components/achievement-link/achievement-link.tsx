import { ReactNode } from "react";
import { wowheadUrl } from "../../helpers/game-flavor";
import "./achievement-link.css";

interface AchievementLinkProps {
  id: number | undefined;
  className?: string;
  children: ReactNode;
}

/** Opens the achievement on Wowhead in a new tab. Wowhead's own tooltip shows on hover. */
function AchievementLink({ id, className, children }: AchievementLinkProps) {
  if (id == null) {
    return <div className={className}>{children}</div>;
  }
  return (
    <a
      className={`achievement-link ${className ?? ""}`}
      href={wowheadUrl(`achievement=${id}`)}
      target="_blank"
      rel="noreferrer"
    >
      {children}
    </a>
  );
}

export default AchievementLink;
