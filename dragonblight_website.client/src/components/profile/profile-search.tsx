import { MagnifyingGlassIcon } from "@radix-ui/react-icons";
import CharacterSearch from "../character-search/character-search";
import ForeverSearch from "../forever/forever-search";
import { getFlavor } from "../../helpers/game-flavor";
import "./profile-search.css";

/** The character search at the top of every character page, as wide as the profile's own column. */
function ProfileSearch() {
  let search = <CharacterSearch placeholder="Search" />;
  if (getFlavor() === "forever") {
    search = <ForeverSearch placeholder="Search" />;
  }
  return (
    <div className="profile-search">
      <MagnifyingGlassIcon width={18} height={18} aria-hidden />
      {search}
    </div>
  );
}

export default ProfileSearch;
