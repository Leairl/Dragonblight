import { Dragonblight } from "../../clients/Dragonblight";
import AchievementLink from "./achievement-link";
import "./title-list.css";

//"Galactic Gladiator: Midnight Season 1" -> "Galactic Gladiator"
function titleName(achievement: Dragonblight.SeasonalAchievement): string {
  return (achievement.name ?? "").split(": ")[0];
}

//"Midnight Season 1" -> "Midnight S1". The first seasons have no expansion in their name and keep it whole
function shortSeason(season: string | undefined): string {
  return (season ?? "").replace(/ Season (\d+)$/, " S$1");
}

/** The titles behind a Gladiator or Rank 1 icon, each with its season and a link to Wowhead. */
function TitleList(props: { achievements: Dragonblight.SeasonalAchievement[] | undefined; noTooltip?: boolean }) {
  return (
    <ul className="title-list">
      {props.achievements?.map((achievement) => (
        <li key={achievement.id}>
          <AchievementLink id={achievement.id} className="title-list-row" noTooltip={props.noTooltip}>
            <span className="title-list-name">{titleName(achievement)}</span>
            <span className="title-list-season">{shortSeason(achievement.season)}</span>
          </AchievementLink>
        </li>
      ))}
    </ul>
  );
}

export default TitleList;
