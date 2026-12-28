// The site logo, over the hero artwork and above the search bar.
function HomeHeader({ small }: { small?: boolean }) {
  let size = "h-auto w-[460px]";
  if (small) {
    // a whole-pixel height, so the text on the page below it stays sharp
    size = "h-[50px] w-auto object-contain";
  }
  return (
    <h1 className="mb-3 flex w-full justify-center">
      {/* the shadow keeps the logo readable over the bright parts of the artwork */}
      <img
        className={`${size} max-w-[85%] [filter:drop-shadow(0_2px_10px_rgba(0,0,0,0.75))]`}
        src="/Nav/db_io.webp"
        alt="Dragonblight.io"
        width={552}
        height={98}
      />
    </h1>
  );
}

export default HomeHeader;
