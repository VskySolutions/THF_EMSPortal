import { boot } from "quasar/wrappers";
import { LoadingBar } from "quasar";

// A screen's script is fetched on the first visit to it. The bar says the click was taken while it comes;
// a screen already in hand changes before the bar would show.
const SHOW_AFTER_MS = 150;

export default boot(({ router }) => {
  // For screen changes only: API calls have their own loaders, so the bar does not follow them.
  LoadingBar.setDefaults({ color: "primary", size: "3px", position: "top", hijackFilter: () => false });

  let waiting = null;
  let shown = false;
  const done = () => {
    clearTimeout(waiting);
    waiting = null;
    if (shown) LoadingBar.stop();
    shown = false;
  };

  router.beforeEach(() => {
    clearTimeout(waiting);
    waiting = setTimeout(() => {
      if (!shown) LoadingBar.start();
      shown = true;
    }, SHOW_AFTER_MS);
  });
  router.afterEach(done);
  router.onError(done);
});
