import { ref, watch, onMounted } from "vue";
import { optionSetApi, getApiErrorMessage } from "services/api";
import { keyedCache, OPTION_SETS_CHANGED } from "composables/sessionCache";

/** A list's active values by key, asked for once and shared: [{ id, value, label, parentItemIds, … }]. */
export const loadOptionSet = keyedCache([OPTION_SETS_CHANGED], (key) =>
  optionSetApi.resolve({ key }).then((items) => items || []));

// A value with no parents is valid under every one: the rule the API applies when handed a parent.
const fitsParent = (item, parentItemId) =>
  !parentItemId || !item.parentItemIds?.length || item.parentItemIds.includes(parentItemId);

// Loads the effective, ordered, active values for a list key — optionally filtered by a parent item for
// dependent lists.
export function useOptionSetOptions (getParams) {
  const options = ref([]);
  const loading = ref(false);
  const error = ref(null);

  const reload = async () => {
    const { key, parentItemId } = getParams() || {};
    if (!key) {
      options.value = [];
      return;
    }
    loading.value = true;
    error.value = null;
    try {
      const items = (await loadOptionSet(key)).filter((i) => fitsParent(i, parentItemId));
      // Keep the raw item so callers can read metadata / default / parent links.
      options.value = items.map((i) => ({ label: i.label, value: i.value, raw: i }));
    } catch (err) {
      error.value = getApiErrorMessage(err);
      options.value = [];
    } finally {
      loading.value = false;
    }
  };

  watch(() => getParams(), reload, { deep: true });
  onMounted(reload);

  return { options, loading, error, reload };
}
