import { FC } from "react";
import { Link } from "react-router";
import { Dragonblight } from "../../../clients/Dragonblight";
import { ClassColor } from "../../../helpers/classColorHelper";
import { formerNames } from "../../../helpers/realmNameHelper";
import "./profile-alts.css";

interface AltCharacterProps {
  alt: Dragonblight.GetAltsResponse;
  to: string;
  // the realm, or the ruleset on Forever, which has no realms
  place: string;
}

// Who an alt is: the first cell of an alt list's row.
const AltCharacter: FC<AltCharacterProps> = ({ alt, to, place }) => {
  function getClassIcon() {
    if (!alt.classchar) {
      return <span className="alt-class-icon" />;
    }
    return (
      <img
        className="alt-class-icon"
        src={`/ClassIcons/${alt.classchar}.png`}
        width={25}
        height={25}
        loading="lazy"
        decoding="async"
        alt={alt.classchar}
      />
    );
  }

  return (
    <div className="alt-cell alt-character">
      <Link to={to}>
        <div className="alt-head">
          {getClassIcon()}
          <span
            className="alt-name"
            style={{ color: ClassColor.get(alt.classchar ?? "") }}
          >
            {alt.name}
          </span>
          <span className="alt-realm">{place}</span>
        </div>
      </Link>
      {alt.previousNames?.length > 0 && (
        <div className="alt-former">{formerNames(alt.previousNames, alt.realm)}</div>
      )}
    </div>
  );
};

export default AltCharacter;
