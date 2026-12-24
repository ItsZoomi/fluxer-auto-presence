import { env } from "./env";

/**
 * While the presence is paused, nothing is pushed to fluxer at all.
 *
 * That is what the phone version of the app needs: both would write the same
 * presence and the one that writes last would win.
 */
let paused = env.PAUSED;

export function isPaused(): boolean {
  return paused;
}

export function setPaused(value: boolean): boolean {
  paused = value;
  return paused;
}

export function togglePaused(): boolean {
  return setPaused(!paused);
}
