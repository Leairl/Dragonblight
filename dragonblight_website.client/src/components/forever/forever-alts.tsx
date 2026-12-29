import { useEffect, useRef, useState } from "react";
import { Button, Dialog, Skeleton } from "@radix-ui/themes";
import { Cross2Icon } from "@radix-ui/react-icons";
import { Link } from "react-router";
import { Dragonblight } from "../../clients/Dragonblight";
import { ClassColor } from "../../helpers/classColorHelper";
import { specDisplayName } from "../../helpers/forever-names";
import AltPending from "../profile/profile-alts/alt-pending";
import { type AltsState, useAlts } from "../profile/profile-alts/use-alts";
import "../profile/profile-alts/profile-alts.css";
import "../cutoffs/estimate-dialog.css";
import "./forever-alts.css";

interface ForeverAltsProps {
  region: string;
  characterSlug: string;
}

// Alt names are "Name Surname", and a character's page is at "name-surname".
function altHref(region: string, alt: Dragonblight.GetAltsResponse): string {
  const slug = (alt.name ?? "").toLowerCase().replace(" ", "-");
  return `/character/${region}/${encodeURIComponent(slug)}`;
}

function specCell(alt: Dragonblight.GetAltsResponse, state: AltsState) {
  if (!alt.spec && alt.pending) {
    return <AltPending state={state} />;
  }
  return specDisplayName(alt.spec ?? "");
}

function levelCell(alt: Dragonblight.GetAltsResponse, state: AltsState) {
  if (!alt.level && alt.pending) {
    return <AltPending state={state} />;
  }
  return alt.level;
}

function classIcon(alt: Dragonblight.GetAltsResponse) {
  if (!alt.classchar) {
    return <span className="alt-class-icon" />;
  }
  return <img className="alt-class-icon" src={`/ClassIcons/${alt.classchar}.png`} width={25} height={25} alt={alt.classchar} />;
}

function AltsHead() {
  return (
    <div className="forever-alts-row forever-alts-head">
      <span>Character</span>
      <span>Spec</span>
      <span>Level</span>
    </div>
  );
}

// Asks for the complete list while it is on the screen, so it is only rendered in the open popup.
function AltsList({ region, characterSlug }: ForeverAltsProps) {
  // Forever has no realms, so the character's slug goes in the server's place too
  const { rows, state } = useAlts(region, characterSlug, characterSlug);

  if (rows.length === 0 && state === "failed") {
    return <div className="forever-alts-note" role="status">Couldn't load alts.</div>;
  }
  if (rows.length === 0 && state === "done") {
    return <div className="forever-alts-note" role="status">No known alts</div>;
  }
  if (rows.length === 0) {
    return (
      <div aria-busy="true" aria-label="Loading alts">
        <AltsHead />
        {[0, 1, 2, 3].map((i) => (
          <div className="forever-alts-row" key={i}>
            <Skeleton width="25px" height="25px" />
            <Skeleton width="150px" height="14px" maxWidth="100%" />
            <Skeleton width="70px" height="14px" />
            <Skeleton width="20px" height="14px" />
          </div>
        ))}
      </div>
    );
  }
  return (
    <>
      <AltsHead />
      {rows.map(({ key, alt }) => (
        <Link className="forever-alts-row" key={key} to={altHref(region, alt)}>
          {classIcon(alt)}
          <span className="forever-alts-who">
            <span style={{ color: ClassColor.get(alt.classchar ?? "") }}>{alt.name}</span>
            <span className="forever-alts-muted">{alt.realm}</span>
          </span>
          <span className="forever-alts-muted">{specCell(alt, state)}</span>
          <span>{levelCell(alt, state)}</span>
        </Link>
      ))}
    </>
  );
}

// The header's alts button, which opens the account's other characters. Give it the character as its key:
// going to an alt's page then closes the popup.
function ForeverAlts(props: ForeverAltsProps) {
  const trigger = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  const [offset, setOffset] = useState(0);

  // how far the profile card's middle is from the window's: the stats beside it push it to the left
  function findCard() {
    const card = trigger.current?.closest(".header-card")?.getBoundingClientRect();
    if (card) {
      setOffset(Math.round(card.left + card.width / 2 - document.documentElement.clientWidth / 2));
    }
  }

  useEffect(() => {
    if (!open) {
      return;
    }
    window.addEventListener("resize", findCard);
    return () => window.removeEventListener("resize", findCard);
  }, [open]);

  function openChanged(next: boolean) {
    if (next) {
      findCard();
    }
    setOpen(next);
  }

  return (
    <Dialog.Root open={open} onOpenChange={openChanged}>
      <Dialog.Trigger>
        <Button ref={trigger} variant="soft" color="gray" size="1" className="forever-alts-button">
          <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
            <circle cx="9" cy="7.5" r="4" />
            <path d="M2 21v-1.5a5 5 0 0 1 5-5h4a5 5 0 0 1 5 5V21" />
            <path d="M16 3.8a4 4 0 0 1 0 7.4" />
            <path d="M22 21v-1.5a5 5 0 0 0-3.5-4.7" />
          </svg>
          Alts
        </Button>
      </Dialog.Trigger>
      <Dialog.Content className="estimate-dialog" maxWidth="min(95vw, 520px)" aria-describedby={undefined}
        style={{ position: "relative", left: offset }}>
        <section className="estimate-card forever-alts-card">
          <header className="estimate-head">
            <Dialog.Title className="estimate-title">Alts</Dialog.Title>
            <Dialog.Close>
              <button type="button" className="estimate-close" aria-label="Close"><Cross2Icon width={18} height={18} /></button>
            </Dialog.Close>
          </header>
          <div className="forever-alts-list">
            <AltsList {...props} />
          </div>
        </section>
      </Dialog.Content>
    </Dialog.Root>
  );
}

export default ForeverAlts;
