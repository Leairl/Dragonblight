import Select, { Option } from "rc-select";
import React, { useState } from "react";
import "../home-page/search-box.less";
import { Link } from "react-router";
import { ClassColor } from "../../helpers/classColorHelper";
import { Dragonblight } from "../../clients/Dragonblight";
import { UsRealms, EuRealms } from "../../clients/ServerNames";
import { flavorHref, getFlavor } from "../../helpers/game-flavor";
import { plainRealmName, realmDisplayName } from "../../helpers/realmNameHelper";
import { useTypedSearch } from "../../helpers/use-typed-search";
import TypingInput from "./typing-input";

//typed out in the empty search box
const exampleSearches = ["Awakenx-Stormrage", "Dopaminex-Dalaran", "Jax-Tichondrius"];

function GetRegionImage(characterSummary: Dragonblight.CharacterProfileSummary) {
  if (characterSummary._links?.self?.href?.includes("us.api")) {
    return `/Regions/us.svg`;
  }
  return `/Regions/eu.svg`;
}

function GetRegion(characterSummary: Dragonblight.CharacterProfileSummary) {
  if (characterSummary._links?.self?.href?.includes("us.api")) {
    return "us";
  }
  return "eu";
}

function GetAddCharacterOption(characterName: string, server: string, region: string) {
  return (
    <Option value={`${characterName}-${realmDisplayName(server)}-${region}`} key={`${characterName}|${server}|${region}|add`}>
      <div className="flex">
        <div className="pr-1">
          <img src={`/Radix/plus.svg`} height="25px" width="25px" style={{ maxHeight: "25px", maxWidth: "25px" }}></img>
        </div>
        {/* not "grow": several stylesheets make .grow a 5px-tall spacer on phones, which squeezed the
            name into a sliver that spilled over the next row */}
        <span className="pl-2 flex-1 min-w-0 break-words">
          {characterName}-{realmDisplayName(server)}
        </span>
        <img src={`/Regions/${region}.svg`} className="flex" height="25px" width="25px" style={{ maxHeight: "25px", maxWidth: "25px" }}></img>
      </div>
    </Option>
  );
}

//the realm typed after the dash, in the form realm names and slugs use
function typedRealm(searchSplit: string[]): string {
  return searchSplit[1].toLowerCase().replace("'", "").replace(" ", "-");
}

//Finds a realm in a list of names that starts with what was typed after the dash, or the first realm when nothing was
function findRealmName(realms: string[], searchSplit: string[]): string | undefined {
  if (searchSplit.length > 1) {
    return realms.find((r) => r.toLowerCase().startsWith(typedRealm(searchSplit)));
  }
  return realms[0];
}

//The same, for retail's realm list from the server, which matches on slugs
function findRealmSlug(realms: Dragonblight.RealmReference[] | undefined, searchSplit: string[]): string | undefined {
  if (searchSplit.length > 1) {
    return realms?.find((r) => r.slug?.toLowerCase().startsWith(typedRealm(searchSplit)))?.slug;
  }
  return realms?.[0].slug;
}

interface RetailRealms {
  us?: Dragonblight.RealmReference[];
  eu?: Dragonblight.RealmReference[];
}

//retail's realms, asked for once a visit
let retailRealms: Promise<RetailRealms> | undefined;

function loadRealms(): Promise<RetailRealms> {
  if (getFlavor() !== "retail") {
    return Promise.resolve({});
  }
  if (retailRealms === undefined) {
    const client = new Dragonblight.RealmClient();
    retailRealms = Promise.all([client.getRealms("us"), client.getRealms("eu")])
      .then(([us, eu]) => ({ us: us.realms, eu: eu.realms }))
      .catch(() => {
        //the characters are still shown, and the next search asks again
        retailRealms = undefined;
        return {};
      });
  }
  return retailRealms;
}

//Searches characters as you type, "Name" or "Name-Realm", and opens the picked character's profile.
//Characters already cached come back from the server; the "add" options load one that isn't yet.
//Used by the home page and the nav bar.
function CharacterSearch(props: { placeholder: string; className?: string }) {
  const [searchResults, setSearchResults] = useState<React.ReactElement[]>();
  const typedSearch = useTypedSearch(SearchAsync);

  //sending in search string to backend
  async function SearchAsync(search: string, isNewest: () => boolean) {
    if (search == "") {
      setSearchResults([]);
      return;
    }
    //the last results stay until the new ones are here
    setSearchResults((shown) => {
      if (shown && shown.length > 0) {
        return shown;
      }
      return [
        <Option key={"loading"} disabled>
          {" "}
          Loading...{" "}
        </Option>,
      ];
    });
    //returning data from character profile summary
    const client = new Dragonblight.SearchClient();
    try {
      const [data, realms] = await Promise.all([client.searchChar(search.replace("'", "").replace(" ", "-")), loadRealms()]);
      if (!isNewest()) {
        return;
      }
      //map does for loop for each item and outputs a new item (converts to new type)
      const mapData = data.map((characterSummary: Dragonblight.CharacterProfileSummary) => {
        return (
          <Option
            value={`${characterSummary.name}-${plainRealmName(characterSummary.realm?.name)}`}
            key={`${characterSummary.name}|${characterSummary.realm?.slug}|${GetRegion(characterSummary)}`}
          >
            <Link to={`/profile/${GetRegion(characterSummary)}/${characterSummary.realm?.slug}/${characterSummary.name}`}>
              <div className="flex">
                <div className="pr-1">
                  <img
                    src={`/ClassIcons/${characterSummary.character_class?.name}.png`}
                    height="25px"
                    width="25px"
                    style={{ maxHeight: "25px", maxWidth: "25px" }}
                  ></img>
                </div>
                <img
                  src={`/Factions/${characterSummary.faction?.name}.png`}
                  className="flex"
                  height="25px"
                  width="25px"
                  style={{ maxHeight: "25px", maxWidth: "25px" }}
                ></img>
                <span className="pl-2 flex-1 min-w-0 break-words" style={{ color: `${ClassColor.get(characterSummary.character_class?.name ?? "")}` }}>
                  {characterSummary.name}-{plainRealmName(characterSummary.realm?.name)}
                </span>
                <img src={GetRegionImage(characterSummary)} className="flex" height="25px" width="25px" style={{ maxHeight: "25px", maxWidth: "25px" }}></img>
              </div>
            </Link>
          </Option>
        );
      });

      //option for user to insert and load a character from search
      const searchSplit = search.split("-");
      const characterName = searchSplit[0];
      //checks through the list of eu and us realms, and connects it with a similar named server typed in search.
      let UsServers = "" as string | undefined;
      let EuServers = "" as string | undefined;
      if (getFlavor() == "classic") {
        UsServers = findRealmName(UsRealms, searchSplit);
        EuServers = findRealmName(EuRealms, searchSplit);
      } else if (getFlavor() == "retail") {
        // when we are looking for a realm, does a comparison from the list of servers we have saved to the one being
        // searched in the search text box. if we get the right slug then it just pulls that slug to the box
        UsServers = findRealmSlug(realms.us, searchSplit);
        EuServers = findRealmSlug(realms.eu, searchSplit);
      }

      //if the character name and server is the same in the search bar as the character not loaded in redis
      if (data.find((c) => c.name == characterName && plainRealmName(c.realm?.name) == plainRealmName(UsServers)) == undefined) {
        if (UsServers != null) {
          mapData.push(GetAddCharacterOption(characterName, UsServers, "us"));
        }
      }
      if (data.find((c) => c.name == characterName && plainRealmName(c.realm?.name) == plainRealmName(EuServers)) == undefined) {
        if (EuServers != null) {
          mapData.push(GetAddCharacterOption(characterName, EuServers, "eu"));
        }
      }
      setSearchResults(mapData);
    } catch (error) {
      console.error(error);
      if (isNewest()) {
        setSearchResults([]);
      }
    }
  }

  let className = "text-white font-thin text-base";
  if (props.className !== undefined) {
    className = props.className;
  }

  return (
    <div className="contents" onKeyDownCapture={typedSearch.onKeyDownCapture}>
      <Select
        onSelect={(_v, option) => {
          const optionsSplit = option.key.split("|");
          const name = optionsSplit[0];
          const server = optionsSplit[1];
          const region = optionsSplit[2];
          window.location.href = flavorHref(`/profile/${region}/${server}/${name}`);
        }}
        mode="combobox"
        notFoundContent={null}
        defaultActiveFirstOption={true}
        className={className}
        getInputElement={() => (
          <TypingInput
            style={{
              outline: "none",
              background: "transparent",
              width: "100%",
            }}
            placeholder={props.placeholder}
            examples={exampleSearches}
          />
        )}
        //value of element is changing (text field is changing per character, and is called)
        //compares what was previously typed to what is currently typed (if false, then print out search box dropdown)
        onChange={typedSearch.onChange}
      >
        {searchResults}
      </Select>
    </div>
  );
}

export default CharacterSearch;
