import React, { FC, useState } from "react";
import Select, { Option } from "rc-select";
import { Dragonblight } from "../../clients/Dragonblight";
import { ClassColor } from "../../helpers/classColorHelper";
import { classIcon, specIcon } from "../../helpers/classIconHelper";
import { plainRealmName, realmDisplayName, realmSlug } from "../../helpers/realmNameHelper";
import { useTypedSearch } from "../../helpers/use-typed-search";
import "../home-page/search-box.less";

interface CompareSearchProps {
  //only characters of this class are offered - a compare only makes sense within one class
  classId: number | undefined;
  className: string | undefined;
  //and only those who logged out in this spec. Undefined where Blizzard doesn't say it (MoP Classic)
  spec: Dragonblight.CharacterProfileSummary["active_spec"];
  //the character already on the left, so it is not offered against itself
  excludeId: number | undefined;
  onPick: (region: string, server: string, name: string) => void;
}

function regionOf(c: Dragonblight.CharacterProfileSummary) {
  return c._links?.self?.href?.includes("us.api") ? "us" : "eu";
}

function iconOf(c: Dragonblight.CharacterProfileSummary): string {
  if (c.active_spec?.name) {
    return specIcon(c.character_class?.name, c.active_spec.name);
  }
  return classIcon(c.character_class?.name);
}

//Picks the character for the right-hand side. Search results are the characters the site has
//already seen, filtered to the left character's class and spec; "Name-Realm" typed in full can also be
//compared directly, and the page checks its class once it loads.
const CompareSearch: FC<CompareSearchProps> = (props) => {
  const [results, setResults] = useState<React.ReactElement[]>();
  const typedSearch = useTypedSearch(search);

  let kind = props.className ?? "";
  if (props.spec?.name) {
    kind = `${props.spec.name} ${kind}`;
  }

  async function search(term: string, isNewest: () => boolean) {
    if (term == "") {
      setResults([]);
      return;
    }
    //the last results stay until the new ones are here
    setResults((shown) => {
      if (shown && shown.length > 0) {
        return shown;
      }
      return [
        <Option key="loading" disabled>
          Loading...
        </Option>,
      ];
    });
    await new Dragonblight.SearchClient()
      .searchChar(term.replace("'", "").replace(" ", "-"), props.classId, props.spec?.id)
      .then((data) => {
        if (!isNewest()) {
          return;
        }
        const matches = data.filter(
          (c) =>
            c.character_class?.id == props.classId &&
            (props.spec?.id == undefined || c.active_spec?.id == props.spec.id) &&
            c.id != props.excludeId
        );
        const options = matches.map((c) => (
          <Option value={`${c.name}-${plainRealmName(c.realm?.name)}`} key={`${c.name}|${c.realm?.slug}|${regionOf(c)}`}>
            <div className="flex items-center">
              <img src={iconOf(c)} title={c.active_spec?.name} alt="" height="22px" width="22px" />
              <img className="ml-1" src={`/Factions/${c.faction?.name}.png`} height="22px" width="22px" />
              <span className="pl-2 flex-1 min-w-0 truncate" style={{ color: ClassColor.get(c.character_class?.name ?? "") }}>
                {c.name}-{plainRealmName(c.realm?.name)}
              </span>
              <img src={`/Regions/${regionOf(c)}.svg`} height="22px" width="22px" />
            </div>
          </Option>
        ));
        //a character the site has not cached yet can still be compared by typing Name-Realm
        const [name, realm] = term.split("-");
        if (name && realm) {
          for (const region of ["us", "eu"]) {
            const slug = realmSlug(realm);
            if (!matches.some((c) => c.name?.toLowerCase() == name.toLowerCase() && c.realm?.slug == slug && regionOf(c) == region)) {
              options.push(
                <Option value={`${name}-${realmDisplayName(slug)}-${region}`} key={`${name}|${slug}|${region}|add`}>
                  <div className="flex items-center">
                    <img src={`/Radix/plus.svg`} height="22px" width="22px" />
                    <span className="pl-2 flex-1 min-w-0 truncate">
                      {name}-{realmDisplayName(slug)}
                    </span>
                    <img src={`/Regions/${region}.svg`} height="22px" width="22px" />
                  </div>
                </Option>
              );
            }
          }
        }
        if (options.length == 0) {
          options.push(
            <Option key="none" disabled>
              No {kind} characters found
            </Option>
          );
        }
        setResults(options);
      })
      .catch(() => {
        if (isNewest()) {
          setResults([]);
        }
      });
  }

  return (
    <div className="contents" onKeyDownCapture={typedSearch.onKeyDownCapture}>
      <Select
        mode="combobox"
        notFoundContent={null}
        defaultActiveFirstOption={true}
        className="text-white font-thin text-base"
        onSelect={(_v, option) => {
          const [name, server, region] = String(option.key).split("|");
          props.onPick(region, server, name);
        }}
        getInputElement={() => (
          <input
            style={{ outline: "none", background: "transparent", width: "100%" }}
            placeholder={`Search ${kind} to compare (Name-Realm)`}
          />
        )}
        onChange={typedSearch.onChange}
      >
        {results}
      </Select>
    </div>
  );
};

export default CompareSearch;
