import React from 'react';
import { BlueTracker } from "./blue-tracker";
import FeaturedStream from "./featured-stream";
import CutoffStrip from "../home-page/cutoff-strip";
import { getFlavor } from "../../helpers/game-flavor";


const News: React.FC = () => {
    return (
        <div className="flex w-full min-w-0 max-w-[var(--db-container)] flex-col gap-9">
            {/* Forever has no ladders, so no cutoffs */}
            {getFlavor() !== "forever" && <CutoffStrip />}
            <FeaturedStream />
            <BlueTracker compact />
        </div>
    );
}
export default News
