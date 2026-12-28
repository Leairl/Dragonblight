import "./hero-backdrop.css";

/** The artwork banner behind the nav bar and the top of the page. It scrolls away with the page. `full` shows the whole picture. */
function HeroBackdrop({ full }: { full?: boolean }) {
  let className = "hero-backdrop";
  if (full) {
    className = "hero-backdrop hero-backdrop-full";
  }
  return (
    <div className={className} aria-hidden="true">
      <img className="hero-backdrop-img" src="/Background/dragonblight-hero.png" alt="" />
      <div className="hero-backdrop-fade" />
    </div>
  );
}

export default HeroBackdrop;
