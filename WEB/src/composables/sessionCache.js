// Lists asked for once and shared by every screen for the session, the way the COP option lists are.
// Each starts again when it can no longer be trusted: another tenant, another person signed in, or a
// saved change to the records behind it (boot/interceptors says which saves those are).

export const OPTION_SETS_CHANGED = "option-sets-changed";
export const USERS_CHANGED = "users-changed";

const ALWAYS = ["tenant-switched", "session-cleared"];

/** Runs `reset` on a tenant switch, a sign-out and each of the named change events. */
export function resetOn (changes, reset) {
  if (typeof window === "undefined") return;
  [...ALWAYS, ...changes].forEach((name) => window.addEventListener(name, reset));
}

/** `load(key)` asked once per key. A failure is not remembered, so the next caller asks again. */
export function keyedCache (changes, load) {
  const held = new Map();
  resetOn(changes, () => held.clear());
  return (key) => {
    if (!held.has(key)) {
      const asked = Promise.resolve(load(key)).catch((err) => {
        if (held.get(key) === asked) held.delete(key);
        throw err;
      });
      held.set(key, asked);
    }
    return held.get(key);
  };
}
