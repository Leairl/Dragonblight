import { useEffect, useState } from "react";

// Loads JSON, showing errorText when that fails; a 404 can have its own text
export function useNewsData<T>(url: string, errorText: string, notFoundText = errorText) {
    const [attempt, retry] = useState(0);
    const key = `${url}:${attempt}`;
    const [result, setResult] = useState<{ key: string; data?: T; error?: string }>();
    useEffect(() => {
        const controller = new AbortController();
        const load = async () => {
            let error = errorText;
            try {
                const response = await fetch(url, { signal: controller.signal });
                if (response.status === 404) {
                    error = notFoundText;
                }
                if (!response.ok) {
                    throw new Error(error);
                }
                const data = await response.json() as T;
                if (!controller.signal.aborted) {
                    setResult({ key, data });
                }
            } catch {
                if (!controller.signal.aborted) {
                    setResult({ key, error });
                }
            }
        };
        load();
        return () => controller.abort();
    }, [url, key, errorText, notFoundText]);

    // a result from an earlier url or attempt counts as still loading
    let current: { data?: T; error?: string } = {};
    if (result?.key === key) {
        current = result;
    }
    return { data: current.data, error: current.error, retry: () => retry(n => n + 1) };
}
