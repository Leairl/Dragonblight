import React from 'react';
import { BlueTracker } from "./blue-tracker";
import FeaturedStream from "./featured-stream";
import WowNews from "./wow-news";
import PvpAddons from "../pvp-addons/pvp-addons";
import "../home-page/home-section.css";


const News: React.FC = () => {
    return (
        <div className="flex w-full min-w-0 flex-col gap-14">
            <FeaturedStream />
            <BlueTracker compact />
            <WowNews />
            <PvpAddons />
        </div>
    );
}
export default News
