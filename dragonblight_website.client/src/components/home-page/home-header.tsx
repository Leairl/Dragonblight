// The site logo, over the hero artwork and above the search bar.
function HomeHeader() {
  return (
    <h1 className="mb-3 flex w-full justify-center">
      {/* the shadow keeps the logo readable over the bright parts of the artwork */}
      <img
        className="h-auto w-[460px] max-w-[85%] [filter:drop-shadow(0_2px_10px_rgba(0,0,0,0.75))]"
        src="/Nav/db_io.webp"
        alt="Dragonblight.io"
        width={552}
        height={98}
      />
    </h1>
  );
}

export default HomeHeader;
