import { useEffect, useState } from "react";
import { Link } from "react-router";
import { ArrowTopRightIcon } from "@radix-ui/react-icons";
import { Dragonblight } from "../../clients/Dragonblight";
import { DiscordMark, PatreonMark, TwitchMark } from "../account/brand-marks";
import { discordUrl, patreonUrl } from "../../helpers/site-links";
import "./support.css";

export default function SupportPage() {
  const [patreonAvailable, setPatreonAvailable] = useState(false);
  useEffect(() => {
    let ignore = false;
    new Dragonblight.SupporterClient().me()
      .then((status) => {
        if (!ignore) {
          setPatreonAvailable(status?.patreonAvailable === true);
        }
      })
      .catch(() => undefined);
    return () => {
      ignore = true;
    };
  }, []);

  return (
    <div className="support-page">
      <h1>Support Me</h1>
      <p className="support-intro">
        Dragonblight is free to use. Ads and supporters help pay for the servers that keep the rankings, profiles and stats
        up to date.
      </p>

      <div className="support-heading"><h2>Patreon</h2></div>
      <ul className="support-list">
        <li className="support-action">
          <div>
            <h3>Become a supporter</h3>
            <p>A monthly pledge on Patreon is the most direct way to keep Dragonblight running and growing. Every bit helps, and it means a lot.</p>
          </div>
          <a className="support-button patreon" href={patreonUrl} target="_blank" rel="noopener noreferrer">
            <span className="support-patreon-mark"><PatreonMark size={14} /></span>
            Support on Patreon
            <ArrowTopRightIcon width={16} height={16} aria-hidden />
          </a>
        </li>
        {patreonAvailable && <li className="support-action">
          <h3>Already pledged</h3>
          <Link className="support-button" to="/account">Link your Patreon</Link>
        </li>}
      </ul>

      <div className="support-heading"><h2>What supporters get</h2><span>From $5 a month</span></div>
      <ul className="support-list">
        <li className="support-perk">
          <div>
            <h3>Featured stream</h3>
            <p>Your Twitch channel on the home page while you are live</p>
          </div>
          <div className="support-example" aria-hidden="true">
            <div className="support-stream">
              <span className="support-live">LIVE</span>
              <span className="support-twitch"><TwitchMark size={13} /></span>
              <span className="support-viewers">1,204</span>
            </div>
          </div>
        </li>
        <li className="support-perk">
          <div>
            <h3>A month of activity</h3>
            <p>See who played over the last 30 days, not just 14</p>
          </div>
          <div className="support-example support-periods" aria-hidden="true">
            <span>7 Days</span><span>14 Days</span><b>1 Month</b>
          </div>
        </li>
        <li className="support-perk">
          <div>
            <h3>Supporter badge</h3>
            <p>On your character profiles</p>
          </div>
          <div className="support-example" aria-hidden="true">
            <span className="support-example-name">Your character</span>
            <img src="/Badges/supporter.png" width={42} height={42} alt="" />
          </div>
        </li>
      </ul>

      <div className="support-heading"><h2>Other ways to help</h2></div>
      <ul className="support-list">
        <li className="support-help"><img src="/Support/share.jpg" alt="" width={38} height={38} /><h3>Share the site</h3></li>
        <li className="support-help"><img src="/Support/bugs.jpg" alt="" width={38} height={38} /><h3>Report bugs</h3></li>
        <li className="support-help"><img src="/Support/features.jpg" alt="" width={38} height={38} /><h3>Suggest features</h3></li>
        <li className="support-action">
          <h3>Thank you for using the site!</h3>
          <a className="support-button" href={discordUrl} target="_blank" rel="noopener noreferrer">
            <DiscordMark />Join the Dragonblight Discord
          </a>
        </li>
      </ul>
    </div>
  );
}
