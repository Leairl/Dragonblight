import { CSSProperties, FC, useState } from "react";
import { useParams } from "react-router";
import { Card, ChevronDownIcon, Skeleton } from "@radix-ui/themes";
import { Dragonblight } from "../../../clients/Dragonblight";
import { realmDisplayName } from "../../../helpers/realmNameHelper";
import { ratingColor } from "../../../helpers/ratingTierHelper";
import { brackets as flavorBrackets } from "../../../helpers/game-flavor";
import { SoloSpecIcon } from "../../../helpers/solo-bracket-specs";
import AltCharacter from "./alt-character";
import AltPending from "./alt-pending";
import { type AltRow, useAlts } from "./use-alts";
import "./profile-alts.css";

interface profileAltProps {
    rewards: Dragonblight.PvpSeasonRewardWithRank[] | [];
}
const ProfileAlts: FC<profileAltProps> = (props) => {
  const [sortBracket, setSortBracket] = useState<string | null>(null);
  const { region, server, characterName } = useParams();
  const { rows, state } = useAlts(region, server?.replace(" ", "-"), characterName);

  const rewardBracket: Record<string, string> = {
    "2v2": "ARENA_2v2",
    "3v3": "ARENA_3v3",
    "5v5": "ARENA_5v5",
    rbg: "BATTLEGROUNDS",
    shuffle: "SHUFFLE",
    blitz: "BLITZ",
  };

  const soloLadders: string[] = flavorBrackets().filter((b) => b === "shuffle" || b === "blitz");
  const brackets = flavorBrackets().filter((b) => !soloLadders.includes(b));

  function sortRating(alt: Dragonblight.GetAltsResponse, bracket: string): number {
    if (!soloLadders.includes(bracket)) {
      return alt.ratings?.[bracket] ?? 0;
    }
    const specs = alt.soloRatings?.filter((soloRating) => soloRating.ladder === bracket) ?? [];
    let best = 0;
    for (const spec of specs) {
      best = Math.max(best, spec.rating ?? 0);
    }
    return best;
  }
  let sortedRows = rows;
  if (sortBracket) {
    // makes a copy of the rows and sorts them by the bracket's rating, highest first
    sortedRows = [...rows];
    sortedRows.sort((row1, row2) => sortRating(row2.alt, sortBracket) - sortRating(row1.alt, sortBracket));
  }

  const gridStyle = {
    //Shuffle and Blitz hold two specs' ratings side by side
    "--alt-wide": ["minmax(200px, 2fr)", ...brackets.map(() => "minmax(56px, 1fr)"), ...soloLadders.map(() => "minmax(126px, 1.6fr)")].join(" "),
    //the ratings alone
    "--alt-narrow": [...brackets.map(() => "minmax(0, 1fr)"), ...soloLadders.map(() => "minmax(0, 1.6fr)")].join(" "),
  } as CSSProperties;
  return (
    <div className="alt-pane">
      <p className="alt-intro">
        Other characters on this Battle.net account.
      </p>
      {state === "loading" && getSkeletons()}
      {state === "done" && rows.length === 0 && (
        <p className="alt-empty">
          No known alts among the characters we have indexed.
        </p>
      )}
      {state === "failed" && rows.length === 0 && (
        <p className="alt-empty">Couldn't load alts.</p>
      )}
      {rows.length > 0 && (
        <div className="alt-cards">
          <div className="alt-grid alt-grid-header" style={gridStyle}>
            <span className="alt-character">Character</span>
            {/* loops through each bracket and if we click a bracket itll set
            that bracket to sortBracket which will compare each alts rating until it is
            ordered by descending.
            */}
            {[...brackets, ...soloLadders].map((bracket) => (
              <button
                key={bracket}
                className={`alt-sort ${sortBracket === bracket ? "alt-sort-active" : ""}`}
                onClick={() => setSortBracket(sortBracket === bracket ? null : bracket)}
              >
                {bracket.toUpperCase()}{sortBracket === bracket && (
                  <span className="chevron-icon">
                  <ChevronDownIcon
                  aria-hidden />
                  </span>)}

              </button>
            ))}
          </div>
          {sortedRows.map(getAltCard)}
        </div>
      )}
    </div>
  );
  function getRating(alt: Dragonblight.GetAltsResponse, bracket: string) {
    const rating = alt.ratings?.[bracket];
    if (rating === undefined && alt.pending) {
      return <AltPending state={state} />;
    }
    if (!rating) {
      return <span className="alt-none">–</span>;
    }
    return <span className={ratingColor(props.rewards, rewardBracket[bracket], rating)}>{rating}</span>;
  }

  function getSoloRatings(alt: Dragonblight.GetAltsResponse, ladder: string, label: string) {
    const specs = alt.soloRatings?.filter((s) => s.ladder === ladder) ?? [];
    if (specs.length === 0 && alt.pending) {
      return <span className="alt-cell" key={ladder}><AltPending state={state} /></span>;
    }
    if (specs.length === 0) {
      return <span className="alt-cell alt-none" key={ladder}>–</span>;
    }

    return (
      <div className="alt-cell alt-solo-cell" key={ladder}>
        {/* loops through specs for solo and checks the highest tier for that characters rating in that spec bracket*/}
        {specs.map((s) => {
          const color = ratingColor(props.rewards, rewardBracket[ladder], s.rating, s.specId);
          return (
            <span className="alt-rating" key={s.slug} title={`${s.specName} · ${label}`}>
              <img className="alt-spec-icon" src={SoloSpecIcon(s)} width={16} height={16} loading="lazy" decoding="async" alt={s.specName} />
              <span className={color}>{s.rating}</span>
            </span>
          );
        })}
      </div>
    );
  }


  function getAltCard({ key, alt }: AltRow) {
    return (
      <Card className="alt-card border-card" key={key}>
        <div className="alt-grid" style={gridStyle}>
          <AltCharacter alt={alt} to={`/profile/${region}/${alt.realm}/${alt.name}`} place={realmDisplayName(alt.realm)} />
          {brackets.map((b) => <span className="alt-cell alt-rating" key={b}>{getRating(alt, b)}</span>)}
          {soloLadders.map((l) => getSoloRatings(alt, l, l === "shuffle" ? "Solo Shuffle" : "Blitz"))}
        </div>

      </Card>
    );
  }

  function getSkeletons() {
    const skeletons = [];
    for (let i = 0; i < 3; i++) {
      skeletons.push(
        <Skeleton key={"AltSkeleton" + i} className="alt-card h-20">
          <Card></Card>
        </Skeleton>
      );
    }
    return <div className="alt-cards">{skeletons}</div>;
  }
};

export default ProfileAlts;
