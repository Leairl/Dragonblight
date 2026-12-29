import { FC, ReactElement, useEffect, useState } from "react";
import { Dragonblight } from "../../../clients/Dragonblight";
import { useParams } from "react-router";
import { Card, Heading, Skeleton, HoverCard, DataList } from "@radix-ui/themes";
import "./profile-rating.css";
import { brackets } from "../../../helpers/game-flavor";
import { bestReward, ratingColor } from "../../../helpers/ratingTierHelper";
import { SoloSpecIcon } from "../../../helpers/solo-bracket-specs";
import RatingHistoryDialog from "./rating-history-dialog";
import TapPopover from "../../tap-popover/tap-popover";


interface ProfileRatingProps {
  characterNotFound?: boolean;
  characterClass: string | undefined;
  characterFaction: string | undefined;
  rewards: Dragonblight.PvpSeasonRewardWithRank[] | [];
}

//a Shuffle or Blitz rating, with its place in the server's list
interface SoloRating {
  statistics: Dragonblight.CharacterPvpBracketStatistics;
  index: number;
}
interface SoloLadder {
  label: string;
  ratings: SoloRating[];
}

const ProfileRating: FC<ProfileRatingProps> = ({ characterNotFound, characterClass, characterFaction, rewards }) => {
  // pulls dictionary of keys from pvp bracket
  const [characterRatings, setcharacterRatings] = useState<
    Dragonblight.CharacterPvpBracketStatistics[]
  >(); //calls schema from argentponywarcraft client
  const [loading, setLoading] = useState<boolean>();
  const { region, server, characterName } = useParams();
  const [highestRatings, setHighestRatings] = useState<{ [key: string]: number }>({});

  //activates useEffect from change in region / server / charactername (when we load new character data)
  //pulls all pvpbracket data from blizzard (or redis) and placing inside of data
  useEffect(() => {
    setLoading(true);
    const CharacterRatingClient = new Dragonblight.PvpStatClient(); //talking to controller
    const slug = server?.replace(" ", "-");
    CharacterRatingClient.getPvPCurrentRating(slug, characterName, region).then(
      //saves data from get controller
      (data) => {
        setcharacterRatings(data); //updates characterRatings data
        setLoading(false);
      }
    );
  }, [region, server, characterName]);
  useEffect(() => {
    setHighestRatings({});
    new Dragonblight.PvpStatClient()
      .getHighestRatings(server?.replace(" ", "-"), characterName, region)
      .then((data) => {
        if (data) {
          setHighestRatings(data);
        }
      })
      .catch(() => setHighestRatings({}));
  }, [region, server, characterName]);

  // The title the rating is eligible for, or "" when it earns none. Retail's reward list only holds
  // rank 1 titles, so retail shows one only for those; classic's has every title.
  function getEligibleTitle(
    bracket: string,
    current_rating: number,
    specId?: number
  ): string {
    const reward = bestReward(rewards, bracket, current_rating, specId, characterFaction);
    // "Venomous Gladiator: Midnight Season 2" -> "Venomous Gladiator"
    const title = reward?.achievement?.name?.split(":")[0];
    if (!title) {
      return "";
    }
    return title;
  }

  return (
    <div className={characterNotFound ? "page-container not-found" : "page-container"}>
      <div className="w-full">{loading || characterNotFound ? getSkeletons() : getRatings()}</div>
    </div>
  );

  function getSkeleton(i: number) {
    return (
      <div className="rating-card" key={"GetRating" + i}>
        <Skeleton
          className={
            i == 0 || i == 2
              ? "mt-5 mb-3 h-20 mobile-padding rating-padding"
              : "mt-5 mb-3 h-20 rating-padding"
          }
          key={"SkeletonRating" + i}
        >
          <Card></Card>
        </Skeleton>
      </div>
    );
  }
  function getSkeletons() {
    const SkeletonCards = [];
    for (let i = 0; i < 3; i++) {
      SkeletonCards.push(getSkeleton(i));
    }
    return (
      <div className="rating-bracket-row flex flex-wrap flex-row justify-end w-full">{SkeletonCards}</div>
    );
  }

  function historyTitle(BracketStatistics: Dragonblight.CharacterPvpBracketStatistics | null, index: number): string {
    const specName = BracketStatistics?.specialization?.name;
    if (!specName) {
      return brackets()[index]?.replace("rbg", "RBG") ?? "";
    }
    if (BracketStatistics?.bracket?.type?.startsWith("BLITZ")) {
      return `${specName} Blitz`;
    }
    return `${specName} Shuffle`;
  }
  function highestFor(BracketStatistics: Dragonblight.CharacterPvpBracketStatistics | null, index: number): number {
    if (BracketStatistics?.specialization?.id != null) {
      return 0;
    }
    return highestRatings[brackets()[index] ?? ""] ?? 0;
  }
  //what a spec's bracket counts: rounds for Shuffle and Blitz, matches for the rest
  function gamesFor(BracketStatistics: Dragonblight.CharacterPvpBracketStatistics | null) {
    if (BracketStatistics?.specialization?.id != null && BracketStatistics.season_round_statistics) {
      return BracketStatistics.season_round_statistics;
    }
    return BracketStatistics?.season_match_statistics;
  }
  function getRatingValue(BracketStatistics: Dragonblight.CharacterPvpBracketStatistics | null, sizeClass: string, triggerClass: string): ReactElement {
    const bracket = BracketStatistics?.bracket?.type ?? "";
    const rating = BracketStatistics?.rating ?? 0;
    const specId = BracketStatistics?.specialization?.id;
    const eligibleTitle = getEligibleTitle(bracket, rating, specId);
    const value = (
      <div className={`${ratingColor(rewards, bracket, rating, specId)} rating-value font-display font-bold text-shadow-md text-shadow-black ${sizeClass}`}>
        {rating}
      </div>
    );
    if (eligibleTitle === "") {
      return value;
    }
    //a rating that earns a title opens it on hover or tap, rather than a line that stretches the card
    return (
      <TapPopover triggerClassName={`${triggerClass} cursor-help`} trigger={value}>
        <div className="text-sm">Eligible for <span className="font-bold">{eligibleTitle}</span></div>
      </TapPopover>
    );
  }
  function getWinLoss(BracketStatistics: Dragonblight.CharacterPvpBracketStatistics | null): ReactElement {
    const stats = gamesFor(BracketStatistics);
    let winRate = "-";
    if (stats?.played) {
      winRate = `${Math.round(((stats.won ?? 0) / stats.played) * 100)}%`;
    }
    return (
      <HoverCard.Root openDelay={150} closeDelay={100}>
        <HoverCard.Trigger>
          {/* the win-loss line opens the popup */}
          <button type="button" className="flex justify-center text-sm cursor-pointer hover:opacity-80">
            <span className="text-green-300">{stats?.won ?? 0}</span>
            &nbsp;-&nbsp;
            <span className="text-red-300">{stats?.lost ?? 0}</span>
          </button>
        </HoverCard.Trigger>
        <HoverCard.Content size="1" side="bottom" align="center">
          <DataList.Root size="1">
            <DataList.Item>
              <DataList.Label>Wins</DataList.Label>
              <DataList.Value className="text-green-300">{stats?.won ?? 0}</DataList.Value>
            </DataList.Item>
            <DataList.Item>
              <DataList.Label>Losses</DataList.Label>
              <DataList.Value className="text-red-300">{stats?.lost ?? 0}</DataList.Value>
            </DataList.Item>
            <DataList.Item>
              <DataList.Label>Win rate</DataList.Label>
              <DataList.Value>{winRate}</DataList.Value>
            </DataList.Item>
          </DataList.Root>
        </HoverCard.Content>
      </HoverCard.Root>
    );
  }
  function getHistory(BracketStatistics: Dragonblight.CharacterPvpBracketStatistics | null, index: number): ReactElement {
    const bracket = BracketStatistics?.bracket?.type ?? "";
    const rating = BracketStatistics?.rating ?? 0;
    const specId = BracketStatistics?.specialization?.id;
    return (
      <RatingHistoryDialog
        title={historyTitle(BracketStatistics, index)}
        bracketType={bracket}
        specId={specId}
        currentRating={rating}
        currentTitle={getEligibleTitle(bracket, rating, specId)}
      />
    );
  }
  function getRatingCard(BracketStatistics: Dragonblight.CharacterPvpBracketStatistics | null, index: number): ReactElement {
    const rated = (BracketStatistics?.rating ?? 0) > 0;
    let cardClass = "rating-padding border-card";
    if (!rated) {
      cardClass += " rating-unplayed";
    }
    return (
      <div className={"pb-10 rating-card"} key={"GetRating" + index}>

        <Card className={cardClass}>
          <Heading size="3" className="text-center">
            {brackets()[index]?.replace("rbg", "RBG")}
          </Heading>
          <div>{getRatingValue(BracketStatistics, "text-3xl flex justify-center", "w-full")}</div>
          {rated && getWinLoss(BracketStatistics)}
          {/* mt-auto pushes the history button and the highest rating under it to the bottom of the card */}
          <div className="rating-card-foot mt-auto pt-2 flex flex-col items-center">
            {rated && getHistory(BracketStatistics, index)}
            {highestFor(BracketStatistics, index) > 0 && (
              <span className="rating-highest text-xs text-center text-gray-400 mt-1">
                Highest<span className="rating-highest-word"> Rating:</span> {highestFor(BracketStatistics, index)}
              </span>
            )}
          </div>
        </Card>
      </div>
    );
  }
  //one spec's Shuffle or Blitz rating in the table
  function getSoloCell(solo: SoloRating | undefined, key: string): ReactElement {
    if (!solo?.statistics.rating) {
      return <td key={key}><div className="rating-solo-cell rating-solo-none">–</div></td>;
    }
    return (
      <td key={key}>
        <div className="rating-solo-cell">
          <div className="rating-solo-numbers">
            {getRatingValue(solo.statistics, "rating-solo-value", "")}
            {getWinLoss(solo.statistics)}
          </div>
          {getHistory(solo.statistics, solo.index)}
        </div>
      </td>
    );
  }
  //Shuffle and Blitz side by side, one row for each specialization
  function getSoloTable(ladders: SoloLadder[]): ReactElement {
    const specs: Dragonblight.CharacterPvpBracketStatistics["specialization"][] = [];
    ladders.forEach((ladder) => ladder.ratings.forEach(({ statistics }) => {
      if (!specs.some((spec) => spec?.id === statistics.specialization?.id)) {
        specs.push(statistics.specialization);
      }
    }));
    return (
      <div className="rating-solo-section">
        <Card className="rating-solo-card border-card">
          <table className="rating-solo-table">
            <thead>
              <tr>
                <th scope="col"><span className="rating-solo-spec-name">Spec</span></th>
                {ladders.map((ladder) => <th scope="col" key={ladder.label}><div className="rating-solo-cell">{ladder.label}</div></th>)}
              </tr>
            </thead>
            <tbody>
              {specs.map((spec, row) => (
                <tr key={spec?.id ?? row}>
                  <th scope="row">
                    <div className="rating-solo-spec">
                      {spec?.name && characterClass && (
                        <img
                          className="rating-spec-icon"
                          src={SoloSpecIcon({ slug: "", className: characterClass, specName: spec.name, specId: spec.id ?? 0 })}
                          alt=""
                        />
                      )}
                      <span className="rating-solo-spec-name">{spec?.name}</span>
                    </div>
                  </th>
                  {ladders.map((ladder) => getSoloCell(ladder.ratings.find(({ statistics }) => statistics.specialization?.id === spec?.id), ladder.label))}
                </tr>
              ))}
            </tbody>
          </table>
        </Card>
      </div>
    );
  }
  //loops through each character rating (remember: characterratings is updated every time the user looks up a character, and has character data from controller)
  function getRatings() {
    const RatingCards: ReactElement[] = [];
    const shuffle: SoloLadder = { label: "Shuffle", ratings: [] };
    const blitz: SoloLadder = { label: "Blitz", ratings: [] };
    if (characterRatings) {
      // the server returns the brackets in brackets() order, and the cards are labelled by position,
      // so the list must not be re-sorted here
      characterRatings.forEach((BracketStatistics, index) => {
        if (BracketStatistics?.bracket?.type?.startsWith("SHUFFLE")) {
          shuffle.ratings.push({ statistics: BracketStatistics, index });
        }
        else if (BracketStatistics?.bracket?.type?.startsWith("BLITZ")) {
          blitz.ratings.push({ statistics: BracketStatistics, index });
        }
        else {
          RatingCards.push(getRatingCard(BracketStatistics, index));
        }
      })
    }

    return (
      <div className="rating-sections flex-wrap flex flex-col items-end">
        <div className="rating-bracket-row flex-wrap flex flex-row ">{RatingCards}</div>
        {(shuffle.ratings.length > 0 || blitz.ratings.length > 0) && getSoloTable([shuffle, blitz])}
      </div>
    );
  }
};
export default ProfileRating;
