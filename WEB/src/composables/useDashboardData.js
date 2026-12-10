import { ref, computed, watch, onMounted, onBeforeUnmount, unref } from "vue";
import { dashboardApi, remsApi, ufNotificationApi, getApiErrorMessage } from "services/api";
import { REMS_STATUS } from "modules/rems/remsStatus";

// Dashboard data composables (WO-73).

const paramsFrom = (dateRange, tenantId) => {
  const params = { dateRange: unref(dateRange) };
  const tid = unref(tenantId);
  if (tid) params.tenantId = tid;
  return params;
};

// ---- Users ----
export function useUserDashboard (dateRange, tenantId = null) {
  const loading = ref(false);
  const error = ref(null);
  const kpis = ref(null);
  const roleDistribution = ref([]);
  const activityFeed = ref([]);

  const refresh = async () => {
    loading.value = true;
    error.value = null;
    try {
      const data = await dashboardApi.users(paramsFrom(dateRange, tenantId));
      kpis.value = data?.kpis ?? null;
      roleDistribution.value = data?.roleDistribution ?? [];
      activityFeed.value = data?.activityFeed ?? [];
    } catch (err) {
      error.value = getApiErrorMessage(err);
    } finally {
      loading.value = false;
    }
  };

  watch(() => [unref(dateRange), unref(tenantId)], refresh);
  onMounted(refresh);

  return { loading, error, refresh, kpis, roleDistribution, activityFeed };
}

// ---- Work (every role) ----
const CARD_ROWS = 5;

// One card's read. Each card has its own, so one failing never blanks the other three.
const useCard = (fetcher) => {
  const loading = ref(false);
  const error = ref(null);
  const data = ref(null);
  const refresh = async () => {
    loading.value = true;
    error.value = null;
    try {
      data.value = await fetcher();
    } catch (err) {
      error.value = getApiErrorMessage(err);
    } finally {
      loading.value = false;
    }
  };
  return { loading, error, data, refresh };
};

// `ownership` is the My Requests view the request cards read: "all", or "mine" for an Admin.
export function useWorkDashboard (ownership) {
  const requests = (params) =>
    remsApi.list({ scope: "partner", ownership: unref(ownership), page: 1, limit: CARD_ROWS, ...params })
      .then((r) => ({ rows: r?.data || [], total: r?.meta?.totalRecords ?? 0 }));

  // Unread first, newest first; read ones only fill what is left of the five.
  const mentions = async () => {
    const unread = await ufNotificationApi.mentions({ page: 1, limit: CARD_ROWS, isRead: false });
    const rows = [...(unread?.data || [])];
    if (rows.length < CARD_ROWS) {
      const read = await ufNotificationApi.mentions({ page: 1, limit: CARD_ROWS - rows.length, isRead: true });
      rows.push(...(read?.data || []));
    }
    return { rows, unread: unread?.meta?.totalRecords ?? 0 };
  };

  const cards = {
    myRequests: useCard(() => requests({ status: REMS_STATUS.DRAFT, sortBy: "updatedOnUtc", descending: true })),
    awaitingCustomers: useCard(() => requests({
      status: REMS_STATUS.AWAITING_CUSTOMER, sortBy: "inviteSentOnUtc", descending: false
    })),
    pendingApprovals: useCard(() => remsApi.approvalDashboard(CARD_ROWS)),
    myMentions: useCard(mentions)
  };

  const all = Object.values(cards);
  const loading = computed(() => all.some((c) => c.loading.value));
  const refresh = () => Promise.all(all.map((c) => c.refresh()));

  // A Super Admin picking another tenant to view changes whose records these are.
  onMounted(() => {
    refresh();
    window.addEventListener("tenant-switched", refresh);
  });
  onBeforeUnmount(() => window.removeEventListener("tenant-switched", refresh));

  return { cards, loading, refresh };
}

// ---- Platform (Super Admin) ----
export function usePlatformDashboard (dateRange, tenantId = null) {
  const loading = ref(false);
  const error = ref(null);
  const tenantKpis = ref(null);
  const tenantHealth = ref([]);
  const growth = ref([]);
  const onboarding = ref([]);
  const systemAlerts = ref([]);
  const userAnalytics = ref(null);

  // The platform endpoint takes no tenantId; `forceRefresh` bypasses the server cache.
  const refresh = async (forceRefresh = false) => {
    loading.value = true;
    error.value = null;
    try {
      const data = await dashboardApi.platform({ dateRange: unref(dateRange) }, forceRefresh);
      tenantKpis.value = data?.tenantKpis ?? null;
      tenantHealth.value = data?.tenantHealth ?? [];
      growth.value = data?.growth ?? [];
      onboarding.value = data?.onboarding ?? [];
      systemAlerts.value = data?.systemAlerts ?? [];
      userAnalytics.value = data?.userAnalytics ?? null;
    } catch (err) {
      error.value = getApiErrorMessage(err);
    } finally {
      loading.value = false;
    }
  };

  watch(() => [unref(dateRange), unref(tenantId)], () => refresh(false));
  onMounted(() => refresh(false));

  return {
    loading,
    error,
    refresh,
    tenantKpis,
    tenantHealth,
    growth,
    onboarding,
    systemAlerts,
    userAnalytics
  };
}
