import { FC } from "react";

/** The dragon, wearing a Santa hat for the holidays. To take the hat off, delete its img. */
const DragonLogo: FC = () => (
  <span className="relative top-[3px] block h-11 w-11">
    <img className="block h-11 w-11" src="/Nav/dragon.png" width={192} height={192} alt="" />
    {/* drawn on the dragon's 192px grid, with 32px more above it and 16px more on the right */}
    <img
      className="pointer-events-none absolute left-0 top-[-16.667%] w-[108.333%] max-w-none"
      src="/Nav/santa-hat.svg"
      width={208}
      height={224}
      alt=""
    />
  </span>
);

export default DragonLogo;
