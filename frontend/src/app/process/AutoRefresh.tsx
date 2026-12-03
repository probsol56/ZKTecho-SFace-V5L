"use client";

import { useEffect } from "react";
import { useRouter } from "next/navigation";

// Re-renders the server component tree on an interval while a job is running, so
// progress shows without a client-side data layer. Rendered only for active jobs:
// once the job finishes the server stops including it and polling stops.
export function AutoRefresh({ intervalMs }: { intervalMs: number }) {
  const router = useRouter();

  useEffect(() => {
    const timer = setInterval(() => router.refresh(), intervalMs);
    return () => clearInterval(timer);
  }, [router, intervalMs]);

  return null;
}
