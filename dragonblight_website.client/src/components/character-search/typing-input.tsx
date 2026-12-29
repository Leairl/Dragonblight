import { InputHTMLAttributes, Ref, useCallback, useEffect, useRef } from "react";

const typeDelay = 95;
const eraseDelay = 40;
const fullDelay = 1900; // how long a finished name stays
const emptyDelay = 450;

interface TypingInputProps extends InputHTMLAttributes<HTMLInputElement> {
  examples: string[];
  ref?: Ref<HTMLInputElement>;
}

/** A text box that types its examples out as its placeholder, one after another. The plain placeholder shows while the
 *  box is in use, and to visitors who asked for less motion. */
function TypingInput({ examples, placeholder = "", ref, ...inputProps }: TypingInputProps) {
  const input = useRef<HTMLInputElement | null>(null);
  //the select around this keeps its own ref to the box
  const setInput = useCallback((element: HTMLInputElement | null) => {
    input.current = element;
    if (typeof ref === "function") {
      ref(element);
    } else if (ref) {
      ref.current = element;
    }
  }, [ref]);

  //written straight to the box, so the select and its results don't render again for every letter
  const exampleText = examples.join("\n");
  useEffect(() => {
    const box = input.current;
    if (box == null || window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
      return;
    }
    const names = exampleText.split("\n");
    let timer = 0;
    let nameIndex = 0;
    let length = 0;
    let erasing = false;

    function step() {
      const name = names[nameIndex];
      let delay = typeDelay;
      if (erasing) {
        length--;
        delay = eraseDelay;
      } else {
        length++;
      }
      box!.placeholder = name.slice(0, length) + "|";
      if (length === name.length) {
        erasing = true;
        delay = fullDelay;
      } else if (length === 0) {
        erasing = false;
        nameIndex = (nameIndex + 1) % names.length;
        delay = emptyDelay;
      }
      timer = window.setTimeout(step, delay);
    }
    function start() {
      window.clearTimeout(timer);
      length = 0;
      erasing = false;
      timer = window.setTimeout(step, emptyDelay);
    }
    function stop() {
      window.clearTimeout(timer);
      box!.placeholder = placeholder;
    }

    if (document.activeElement !== box) {
      start();
    }
    box.addEventListener("focus", stop);
    box.addEventListener("blur", start);
    return () => {
      stop();
      box.removeEventListener("focus", stop);
      box.removeEventListener("blur", start);
    };
  }, [exampleText, placeholder]);

  return <input {...inputProps} ref={setInput} placeholder={placeholder} aria-label={placeholder} />;
}

export default TypingInput;
