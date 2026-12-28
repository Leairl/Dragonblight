import { FC, useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { Skeleton } from "@radix-ui/themes";
import { Dragonblight } from "../../clients/Dragonblight";
import { GameFlavor, getFlavor } from "../../helpers/game-flavor";
import "./cutoff-strip.css";

interface LoadedCutoffs {
  region: string;
  rewards: Dragonblight.PvpSeasonRewardWithRank[];
}

interface CutoffCard {
  // Blizzard's bracket type
  type: string;
  label: string;
  // what the bracket's top title has in its name, so a lower tier is never shown in its place
  titles: string[];
}

const cardsByFlavor: Record<GameFlavor, CutoffCard[]> = {
  retail: [
    { type: "ARENA_3v3", label: "Rank 1 · 3v3 Arena", titles: [" Gladiator"] },
    { type: "SHUFFLE", label: "Rank 1 · Solo Shuffle", titles: [" Legend"] },
    { type: "BLITZ", label: "Rank 1 · Blitz", titles: [" Marshal", " Warlord"] },
  ],
  classic: [
    { type: "ARENA_2v2", label: "Rank 1 · 2v2 Arena", titles: [" Gladiator"] },
    { type: "ARENA_3v3", label: "Rank 1 · 3v3 Arena", titles: [" Gladiator"] },
    { type: "BATTLEGROUNDS", label: "Hero · RBG", titles: ["Hero of the "] },
  ],
  forever: [],
};

interface Cutoff {
  rating: number;
  // how far it moved in 24 hours, undefined when that isn't known
  change?: number;
}

// The bracket's top title cutoff. Shuffle and Blitz have one per spec, so it is the highest spec's.
function topCutoff(rewards: Dragonblight.PvpSeasonRewardWithRank[], card: CutoffCard): Cutoff | undefined {
  let rating = 0;
  let knownRating = 0;
  let dayAgo = 0;
  for (const reward of rewards) {
    const name = reward.achievement?.name ?? "";
    const matches = reward.bracket?.type === card.type
      && reward.rating_cutoff > 0
      && card.titles.some((title) => name.includes(title));
    if (!matches) {
      continue;
    }
    rating = Math.max(rating, reward.rating_cutoff);
    if (reward.cutoff_change != null) {
      knownRating = Math.max(knownRating, reward.rating_cutoff);
      dayAgo = Math.max(dayAgo, reward.rating_cutoff - reward.cutoff_change);
    }
  }
  if (rating === 0) {
    return undefined;
  }
  if (knownRating !== rating) {
    return { rating };
  }
  // another spec may have been highest a day ago, so compare the highest then with the highest now
  return { rating, change: rating - dayAgo };
}

const CutoffChange: FC<{ change?: number }> = ({ change }) => {
  if (!change) {
    return null;
  }
  if (change > 0) {
    return <span className="home-cutoff-change home-cutoff-up">+{change} (24h)</span>;
  }
  return <span className="home-cutoff-change home-cutoff-down">{change} (24h)</span>;
};

const CutoffStrip: FC = () => {
  const [params] = useSearchParams();
  let region = "us";
  if (params.get("region") === "eu") {
    region = "eu";
  }
  const cards = cardsByFlavor[getFlavor()];
  const hasCards = cards.length > 0;
  const [loaded, setLoaded] = useState<LoadedCutoffs>();

  useEffect(() => {
    if (!hasCards) {
      return;
    }
    // a slow answer for the region just left must not replace the current one
    let current = true;
    const load = async () => {
      const client = new Dragonblight.PvpLeaderboardClient();
      const rewards = await client.getPvPRewards(region).catch(() => []);
      if (current) {
        setLoaded({ region, rewards: rewards ?? [] });
      }
    };
    load();
    return () => {
      current = false;
    };
  }, [region, hasCards]);

  if (!hasCards) {
    return null;
  }

  if (loaded?.region !== region) {
    return (
      <div className="home-cutoffs" aria-hidden="true">
        {cards.map((card) => (
          <div key={card.type} className="db-card home-cutoff">
            <span className="home-cutoff-label"><Skeleton>{card.label} (US)</Skeleton></span>
            <div className="home-cutoff-values">
              <span className="home-cutoff-rating"><Skeleton>0000</Skeleton></span>
            </div>
          </div>
        ))}
      </div>
    );
  }

  const shown = cards.flatMap((card) => {
    const cutoff = topCutoff(loaded.rewards, card);
    if (cutoff === undefined) {
      return [];
    }
    return [{ card, cutoff }];
  });
  if (shown.length === 0) {
    return null;
  }

  return (
    <section className="home-cutoffs" aria-label="Cutoffs">
      {shown.map(({ card, cutoff }) => (
        <Link key={card.type} className="db-card home-cutoff" to={`/cutoffs/${region}`}>
          <span className="home-cutoff-label">{card.label} ({region.toUpperCase()})</span>
          <div className="home-cutoff-values">
            <span className="home-cutoff-rating">{cutoff.rating}</span>
            <CutoffChange change={cutoff.change} />
          </div>
        </Link>
      ))}
    </section>
  );
};

export default CutoffStrip;
