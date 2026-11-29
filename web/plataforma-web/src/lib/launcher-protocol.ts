"use client";

export function tryOpenGameInLauncher(
  gameSlug: string,
  onFallbackNeeded: () => void,
): void {
  const encoded = encodeURIComponent(gameSlug);
  const protocolUri = `onfire://game/${encoded}`;

  let opened = false;

  const markOpened = () => {
    opened = true;
    cleanup();
  };

  const onVisibilityChange = () => {
    if (document.visibilityState === "hidden") {
      markOpened();
    }
  };

  const cleanup = () => {
    window.removeEventListener("blur", markOpened);
    document.removeEventListener("visibilitychange", onVisibilityChange);
  };

  window.addEventListener("blur", markOpened, { once: true });
  document.addEventListener("visibilitychange", onVisibilityChange);

  window.location.assign(protocolUri);

  window.setTimeout(() => {
    cleanup();
    if (!opened && document.visibilityState === "visible") {
      onFallbackNeeded();
    }
  }, 1600);
}
