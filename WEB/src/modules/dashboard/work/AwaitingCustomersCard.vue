<template>
  <dashboard-widget-wrapper
    :widget-key="widgetKey"
    :title="title"
    :loading="loading"
    :error="error"
    :collapsed="collapsed"
    action-label="View all"
    :action-route="listRoute"
    @retry="$emit('retry')"
    @update:collapsed="(v) => $emit('update:collapsed', v)"
  >
    <template #title-append>
      <q-badge v-if="data" color="primary" class="q-ml-sm" :label="data.total" />
    </template>

    <div v-if="!data?.rows.length" class="text-grey-6 q-pa-md text-center">No requests are waiting on a client.</div>
    <q-list v-else separator>
      <work-request-row
        v-for="row in data.rows"
        :key="row.id"
        :number="row.remsNumber"
        :client-name="row.clientName"
        :client-name-suffix="row.clientNameSuffix"
        :to="{ name: 'rems_request', params: { id: row.id } }"
      >
        <span class="text-grey-8">{{ waiting(row.inviteSentOnUtc) }}</span>
        <q-tooltip v-if="row.inviteSentOnUtc">Sent to the client on {{ formatDateTime(row.inviteSentOnUtc) }}</q-tooltip>
      </work-request-row>
    </q-list>
  </dashboard-widget-wrapper>
</template>

<script setup>
import { computed } from "vue";
import DashboardWidgetWrapper from "components/dashboard/DashboardWidgetWrapper.vue";
import WorkRequestRow from "modules/dashboard/work/WorkRequestRow.vue";
import { useDateFormat } from "composables/useDateFormat";
import { REMS_STATUS } from "modules/rems/remsStatus";

const props = defineProps({
  widgetKey: { type: String, default: "" },
  title: { type: String, default: "Awaiting Customers" },
  loading: { type: Boolean, default: false },
  error: { type: [String, null], default: null },
  collapsed: { type: Boolean, default: false },
  // { rows, total }: the five waiting longest and how many are waiting in all.
  data: { type: [Object, null], default: null },
  ownership: { type: String, default: "all" }
});
defineEmits(["retry", "update:collapsed"]);

const { formatDateTime } = useDateFormat();

const DAY_MS = 86400000;
// The API's instants are UTC whether or not they say so.
const utcMs = (value) => {
  const s = String(value);
  return new Date(/[zZ]$|[+-]\d\d:?\d\d$/.test(s) ? s : `${s}Z`).getTime();
};
const waiting = (sentOnUtc) => {
  if (!sentOnUtc) return "—";
  const days = Math.max(0, Math.floor((Date.now() - utcMs(sentOnUtc)) / DAY_MS));
  if (days === 0) return "Today";
  return days === 1 ? "1 day" : `${days} days`;
};

const listRoute = computed(() => ({
  name: "rems_partner",
  query: { status: REMS_STATUS.AWAITING_CUSTOMER, ownership: props.ownership }
}));
</script>
