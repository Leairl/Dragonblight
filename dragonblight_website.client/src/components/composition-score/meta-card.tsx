import React from "react";
import { Dragonblight } from "../../clients/Dragonblight";
import { ClassColor } from "../../helpers/classColorHelper";
import { GameFlavor } from "../../helpers/game-flavor";
import { SpecProfile, SpecScore } from "../../helpers/composition-score";
import { latestTuning, TuningDirection, tuningFor } from "../../helpers/tuning-notes";
import { SpecName } from "./score-breakdown";

const directionClasses: Record<TuningDirection, string> = { Buff: "good", Nerf: "worst", Mixed: "bad", "PvE only": "quiet" };

//typed Date by NSwag, but the generated client never parses dates, so an ISO string arrives at runtime
function formatTime(value: Date | string | undefined): string {
  if (!value) {
    return "";
  }
  return new Date(value).toLocaleString(undefined, { month: "short", day: "numeric", hour: "numeric", minute: "2-digit" });
}

function formatDay(value: Date | string | undefined): string {
  if (!value) {
    return "";
  }
  return new Date(value).toLocaleDateString(undefined, { month: "short", day: "numeric" });
}

//Each spec's base score, then its recent win rate and latest tuning. Win rates come from the 3v3 activity still kept,
//and tuning from the latest Blizzard post. The page fetches the win rates, since the score's live data uses them too.
//Tuning doesn't change the score yet.
const MetaCard: React.FC<{ specScores: SpecScore[]; flavor: GameFlavor; winRates?: Dragonblight.SpecWinRates; loading: boolean }> = (props) => {
  const winRates = props.winRates;
  const tuning = latestTuning(props.flavor);
  const team = props.specScores.map((score) => score.spec);
  //a team can have the same spec twice, and its note is only worth reading once
  const tunedSpecs = team.filter((spec, index) => team.indexOf(spec) === index && tuning && tuningFor(tuning, spec.className, spec.specName));

  function winRateCells(spec: SpecProfile): React.ReactNode {
    if (props.loading) {
      return (
        <>
          <td className="quiet">…</td>
          <td className="quiet">…</td>
        </>
      );
    }
    const found = winRates?.specs.find((s) => s.className === spec.className && s.specName === spec.specName);
    if (!found || found.wins + found.losses === 0) {
      return (
        <>
          <td className="quiet">None</td>
          <td className="quiet">0</td>
        </>
      );
    }
    const games = found.wins + found.losses;
    const title = `${found.wins} wins, ${found.losses} losses from ${found.players} players`;
    return (
      <>
        <td title={title}><b>{(found.wins / games * 100).toFixed(1)}%</b></td>
        <td className="quiet" title={title}>{games}</td>
      </>
    );
  }

  function tuningCell(spec: SpecProfile): React.ReactNode {
    if (!tuning) {
      return <td className="quiet">None</td>;
    }
    const note = tuningFor(tuning, spec.className, spec.specName);
    if (!note) {
      return <td className="quiet">No change</td>;
    }
    return <td className={directionClasses[note.direction]} title={note.changes.join("\n")}>{note.direction}</td>;
  }

  let windowText = "US 3v3, no recent games";
  let windowTitle: string | undefined;
  if (props.loading) {
    windowText = "US 3v3";
  } else if (winRates?.from) {
    const from = formatDay(winRates.from);
    const to = formatDay(winRates.to);
    windowText = `US 3v3, ${from} to ${to}`;
    if (from === to) {
      windowText = `US 3v3, ${from}`;
    }
    windowTitle = `${formatTime(winRates.from)} to ${formatTime(winRates.to)}`;
  }

  return (
    <section className="comp-card">
      <div className="comp-top"><h2>Base scores</h2></div>
      <table className="comp-base">
        <tbody>
          {props.specScores.map(({ spec, baseScore }, slot) => (
            <tr key={slot}>
              <td><SpecName spec={spec} /></td>
              <td><span className="comp-bar"><i style={{ width: `${baseScore}%`, backgroundColor: ClassColor.get(spec.className) }} /></span></td>
              <td>{baseScore.toFixed(1)}</td>
            </tr>
          ))}
        </tbody>
      </table>

      <div className="comp-top"><h2>Meta this week</h2></div>
      <table>
        <thead>
          <tr>
            <th>Spec</th>
            <th>Win rate</th>
            <th>Games</th>
            <th>Tuning</th>
          </tr>
        </thead>
        <tbody>
          {team.map((spec, slot) => (
            <tr key={slot}>
              <td><SpecName spec={spec} short /></td>
              {winRateCells(spec)}
              {tuningCell(spec)}
            </tr>
          ))}
        </tbody>
      </table>
      {tuning && tunedSpecs.map((spec) => (
        <p key={`${spec.className}:${spec.specName}`} className="comp-note">
          <b style={{ color: ClassColor.get(spec.className) }}>{spec.specName} {spec.className}</b>: {tuningFor(tuning, spec.className, spec.specName)?.changes[0]}
        </p>
      ))}
      {tuning && (
        <p className="comp-note">
          <a href={tuning.url} title={`Live ${tuning.liveDate}`} target="_blank" rel="noopener noreferrer">{tuning.title}</a>
        </p>
      )}
      <p className="comp-note" title={windowTitle}>{windowText}</p>
    </section>
  );
};

export default MetaCard;
