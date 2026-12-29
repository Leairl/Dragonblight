import React from "react";
import { Skeleton } from "@radix-ui/themes";
import { ClassColor } from "../../helpers/classColorHelper";
import { classIcon } from "../../helpers/classIconHelper";
import { formatCount, formatPlayers, formatShare } from "./stats-format";

interface ClassBarProps {
  //most played first
  classes: { className: string; count: number }[];
  total: number;
  selectedClass: string | null;
  onSelect: (className: string) => void;
  loading: boolean;
  skeletonClasses: number;
}

//Every class with its share of the players. Picking one filters the tables under it.
const ClassBar: React.FC<ClassBarProps> = (props) => {
  function buttonClass(className: string): string {
    if (props.selectedClass === className) {
      return "stats-class on";
    }
    if (props.selectedClass !== null) {
      return "stats-class dimmed";
    }
    return "stats-class";
  }

  if (props.loading) {
    return (
      <div className="stats-classes" aria-busy="true">
        {Array.from({ length: props.skeletonClasses }, (_, i) => (
          <div key={i} className="stats-class">
            <Skeleton className="stats-class-icon" />
            {/* blank, so the row keeps its height */}
            <b>&nbsp;</b>
            <small>&nbsp;</small>
          </div>
        ))}
      </div>
    );
  }
  if (props.classes.length === 0) {
    return null;
  }
  return (
    <div className="stats-classes" role="group" aria-label="Classes">
      {props.classes.map((entry) => {
        const share = formatShare(entry.count, props.total);
        return (
          <button
            key={entry.className}
            type="button"
            className={buttonClass(entry.className)}
            style={{ "--class-color": ClassColor.get(entry.className) } as React.CSSProperties}
            aria-pressed={props.selectedClass === entry.className}
            aria-label={`${entry.className}, ${formatPlayers(entry.count)}, ${share}`}
            onClick={() => props.onSelect(entry.className)}
          >
            <img className="stats-class-icon" src={classIcon(entry.className)} alt="" />
            <b>{share}</b>
            <small>{formatCount(entry.count)}</small>
          </button>
        );
      })}
    </div>
  );
};

export default ClassBar;
