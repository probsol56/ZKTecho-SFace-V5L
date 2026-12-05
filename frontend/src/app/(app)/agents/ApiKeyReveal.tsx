"use client";

import { useState } from "react";

type CopyState = "idle" | "copied" | "failed";

// Shows a freshly issued key the one time it exists outside the agent. The input is
// read-only and selectable so copying still works when the clipboard API is blocked
// (plain HTTP on a LAN is not a secure context).
export function ApiKeyReveal({ agentName, apiKey, onDone }: { agentName: string; apiKey: string; onDone: () => void }) {
  const [copyState, setCopyState] = useState<CopyState>("idle");

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(apiKey);
      setCopyState("copied");
    } catch (error: unknown) {
      // Clipboard access denied or unavailable - the key stays selectable below.
      console.warn("Clipboard write failed", error instanceof Error ? error.name : "unknown");
      setCopyState("failed");
    }
  };

  return (
    <div className="flex flex-col gap-4">
      <p className="text-sm text-foreground">
        Put this key in the Site Agent&apos;s configuration for <span className="font-semibold">{agentName}</span>.
      </p>
      <p className="rounded-md border border-gold bg-gold-soft px-3 py-2 text-sm text-foreground" role="alert">
        This is the only time the key is shown. If it is lost, rotate the key and update the agent.
      </p>
      <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
        API key
        <input
          readOnly
          value={apiKey}
          onFocus={(e) => e.currentTarget.select()}
          className="rounded-md border border-border-strong bg-background px-3 py-2 font-mono text-sm text-foreground"
        />
      </label>
      <p className="min-h-5 text-sm text-muted" aria-live="polite">
        {copyState === "copied" && "Copied to clipboard."}
        {copyState === "failed" && "Copy was blocked by the browser - select the key above and copy it manually."}
      </p>
      <div className="flex justify-end gap-2">
        <button
          type="button"
          onClick={() => void handleCopy()}
          className="rounded-md border border-border-strong px-4 py-2 text-sm font-medium text-foreground transition-colors hover:bg-background"
        >
          Copy key
        </button>
        <button
          type="button"
          onClick={onDone}
          className="rounded-md bg-ink px-4 py-2 text-sm font-medium text-ink-foreground transition-colors hover:bg-ink-hover"
        >
          I&apos;ve saved it
        </button>
      </div>
    </div>
  );
}
