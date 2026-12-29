import React, { useRef, useState } from "react";

export interface ScoreTab {
  key: string;
  title: string;
  content: React.ReactNode;
}

//Plain text tabs. A tab that a new team doesn't have falls back to the first one
const ScoreTabs: React.FC<{ tabs: ScoreTab[] }> = (props) => {
  const [openKey, setOpenKey] = useState("");
  const buttons = useRef<(HTMLButtonElement | null)[]>([]);
  const openIndex = Math.max(0, props.tabs.findIndex((tab) => tab.key === openKey));

  function handleKeyDown(event: React.KeyboardEvent) {
    let next: number;
    if (event.key === "ArrowRight") {
      next = (openIndex + 1) % props.tabs.length;
    } else if (event.key === "ArrowLeft") {
      next = (openIndex + props.tabs.length - 1) % props.tabs.length;
    } else {
      return;
    }
    event.preventDefault();
    setOpenKey(props.tabs[next].key);
    buttons.current[next]?.focus();
  }

  function tabIndexFor(index: number): number {
    if (index === openIndex) {
      return 0;
    }
    return -1;
  }

  return (
    <section className="comp-card comp-notes">
      <div className="comp-tabs" role="tablist" onKeyDown={handleKeyDown}>
        {props.tabs.map((tab, index) => (
          <button
            key={tab.key}
            ref={(button) => {
              buttons.current[index] = button;
            }}
            type="button"
            role="tab"
            id={`comp-tab-${tab.key}`}
            aria-controls={`comp-panel-${tab.key}`}
            aria-selected={index === openIndex}
            tabIndex={tabIndexFor(index)}
            onClick={() => setOpenKey(tab.key)}
          >
            {tab.title}
          </button>
        ))}
      </div>
      {props.tabs.map((tab, index) => (
        <div key={tab.key} role="tabpanel" id={`comp-panel-${tab.key}`} aria-labelledby={`comp-tab-${tab.key}`} hidden={index !== openIndex}>
          {tab.content}
        </div>
      ))}
    </section>
  );
};

export default ScoreTabs;
