import React from "react";
import { Skeleton } from "@radix-ui/themes";
import { formatCount, formatShare } from "./stats-format";

//One glass card of ranked rows, shared by the specs, the races and the compositions.

export interface StatsTableRow {
  key: string;
  name: React.ReactNode;
  role?: string;
  count: number;
  barColor?: string;
  //the place in the whole list, which a filtered list keeps
  rank: number;
  selected?: boolean;
  dimmed?: boolean;
  onClick?: () => void;
}

interface StatsTableProps {
  title: string;
  //the small text across from the title
  note: string;
  nameHeader: string;
  countHeader: string;
  rows: StatsTableRow[];
  //what the shares are out of, and the count that fills a whole bar
  total: number;
  max: number;
  showRoles?: boolean;
  loading: boolean;
  skeletonRows: number;
  emptyText: string;
  className: string;
}

const StatsTable: React.FC<StatsTableProps> = (props) => {
  function nameCell(row: StatsTableRow) {
    if (row.onClick) {
      return (
        <button type="button" className="stats-name" aria-pressed={row.selected} onClick={row.onClick}>
          {row.name}
        </button>
      );
    }
    return <div className="stats-name">{row.name}</div>;
  }

  function rowClass(row: StatsTableRow): string {
    if (row.selected) {
      return "on";
    }
    if (row.dimmed) {
      return "dimmed";
    }
    return "";
  }

  const isEmpty = !props.loading && props.rows.length === 0;

  return (
    <section className={"stats-card " + props.className} aria-busy={props.loading}>
      <header>
        <h2>{props.title}</h2>
        {!props.loading && !isEmpty && <span>{props.note}</span>}
        {props.loading && <Skeleton width="90px" height="14px" />}
      </header>
      {isEmpty && <p className="stats-empty">{props.emptyText}</p>}
      {!isEmpty && (
        <table className="stats-table">
          <thead>
            <tr>
              <th className="stats-rank">#</th>
              <th>{props.nameHeader}</th>
              {props.showRoles && <th className="stats-role">Role</th>}
              <th className="stats-number">{props.countHeader}</th>
              <th className="stats-number">Share</th>
              <th className="stats-bar" aria-hidden="true"></th>
            </tr>
          </thead>
          <tbody>
            {props.loading && Array.from({ length: props.skeletonRows }, (_, i) => (
              <tr key={i}>
                <td className="stats-rank">{i + 1}</td>
                <td>
                  <div className="stats-name">
                    <Skeleton width="20px" height="20px" />
                    {/* uneven widths, like real names */}
                    <Skeleton width={90 + (i * 37) % 50 + "px"} height="12px" />
                  </div>
                </td>
                {props.showRoles && <td className="stats-role"><Skeleton width="44px" height="12px" /></td>}
                <td className="stats-number"><Skeleton className="ml-auto" width="28px" height="12px" /></td>
                <td className="stats-number"><Skeleton className="ml-auto" width="34px" height="12px" /></td>
                <td className="stats-bar" aria-hidden="true"></td>
              </tr>
            ))}
            {!props.loading && props.rows.map((row) => (
              <tr key={row.key} className={rowClass(row)} style={{ "--row-color": row.barColor } as React.CSSProperties}>
                <td className="stats-rank">{row.rank}</td>
                <td>{nameCell(row)}</td>
                {props.showRoles && <td className="stats-role">{row.role}</td>}
                <td className="stats-number">{formatCount(row.count)}</td>
                <td className="stats-number stats-share">{formatShare(row.count, props.total)}</td>
                <td className="stats-bar" aria-hidden="true">
                  <i style={{ "--fill": row.count / props.max } as React.CSSProperties} />
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
};

export default StatsTable;
