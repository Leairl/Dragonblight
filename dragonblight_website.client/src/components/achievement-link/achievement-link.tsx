import { ReactNode } from "react";
import { wowheadUrl } from "../../helpers/game-flavor";
import { placeTooltipBeside, stopPlacingTooltip } from "../../helpers/wowhead-tooltip-place";
import "./achievement-link.css";

interface AchievementLinkProps {
  id: number | undefined;
  className?: string;
  noTooltip?: boolean;
  children: ReactNode;
}

/** Opens the achievement on Wowhead in a new tab. Wowhead's own tooltip shows on hover, unless noTooltip is set. */
function AchievementLink({ id, className, noTooltip = false, children }: AchievementLinkProps) {
  if (id == null) {
    return <div className={className}>{children}</div>;
  }
  return (
    <a
      className={`achievement-link ${className ?? ""}`}
      href={wowheadUrl(`achievement=${id}`)}
      target="_blank"
      rel="noreferrer"
      data-disable-wowhead-tooltip={noTooltip}
      onPointerEnter={(e) => {
        if (e.pointerType === "mouse" && !noTooltip) {
          placeTooltipBeside(e.currentTarget);
        }
      }}
      onPointerLeave={stopPlacingTooltip}
    >
      {children}
    </a>
  );
}

export default AchievementLink;
