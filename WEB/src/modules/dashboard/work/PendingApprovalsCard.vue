<template>
  <dashboard-widget-wrapper
    :widget-key="widgetKey"
    :title="title"
    :loading="loading"
    :error="error"
    :collapsed="collapsed"
    :alert="awaitingYou > 0"
    action-label="Approvals"
    :action-route="inboxRoute"
    @retry="$emit('retry')"
    @update:collapsed="(v) => $emit('update:collapsed', v)"
  >
    <template v-if="$q.screen.gt.xs" #title-append>
      <q-badge v-if="awaitingYou" color="warning" class="q-ml-sm" :label="`${awaitingYou} for you`" />
      <q-badge v-if="withOthers" outline color="primary" class="q-ml-sm" :label="`${withOthers} with others`" />
    </template>

    <div v-if="!data?.rows.length" class="text-grey-6 q-pa-md text-center">No approvals are pending.</div>
    <template v-else>
      <!-- On a phone the two counts do not fit beside the title, so they sit above the list instead. -->
      <div v-if="$q.screen.xs" class="row items-center q-mb-xs">
        <q-badge v-if="awaitingYou" color="warning" class="q-mr-sm" :label="`${awaitingYou} for you`" />
        <q-badge v-if="withOthers" outline color="primary" :label="`${withOthers} with others`" />
      </div>
      <!-- The reader's own decisions come first from the server; the rest are with other approvers. -->
      <q-list separator>
        <work-request-row
          v-for="row in data.rows"
          :key="row.remsId"
          :number="row.remsNumber"
          :client-name="row.clientName"
          :client-name-suffix="row.clientNameSuffix"
          :to="row.taskId
            ? { name: 'rems_approval_task', params: { taskId: row.taskId } }
            : { name: 'rems_request', params: { id: row.remsId } }"
        >
          <div class="row items-center no-wrap">
            <q-icon v-if="row.taskId" name="o_pending_actions" color="warning" size="18px" class="q-mr-xs">
              <q-tooltip>Waiting on your decision</q-tooltip>
            </q-icon>
            <app-option-badge :option="statusOption(row)" />
          </div>
        </work-request-row>
      </q-list>
      <div v-if="withOthers" class="row justify-end q-mt-sm">
        <q-btn
          flat dense no-caps size="sm" color="primary" icon-right="o_chevron_right"
          :label="seesTenant ? 'All requests in approval' : 'My requests in approval'"
          :to="requestsRoute"
        />
      </div>
    </template>
  </dashboard-widget-wrapper>
</template>

<script setup>
import { computed } from "vue";
import DashboardWidgetWrapper from "components/dashboard/DashboardWidgetWrapper.vue";
import AppOptionBadge from "components/common/AppOptionBadge.vue";
import WorkRequestRow from "modules/dashboard/work/WorkRequestRow.vue";
import { useDateFormat } from "composables/useDateFormat";
import { useRemsMeta } from "modules/rems/useRemsMeta";
import { REMS_STATUS } from "modules/rems/remsStatus";

const props = defineProps({
  widgetKey: { type: String, default: "" },
  title: { type: String, default: "Pending Approvals" },
  loading: { type: Boolean, default: false },
  error: { type: [String, null], default: null },
  collapsed: { type: Boolean, default: false },
  // { rows, awaitingYouCount, withOthersCount }: open rounds only; a row with a taskId waits on the reader.
  data: { type: [Object, null], default: null },
  seesTenant: { type: Boolean, default: false },
  ownership: { type: String, default: "all" }
});
defineEmits(["retry", "update:collapsed"]);

const { formatDateTime } = useDateFormat();
const { roundStatusOption } = useRemsMeta();

// Every row is an open round, so the badge is Pending or Partially Approved, as the Approvals list shows it.
const statusOption = (row) => {
  const option = roundStatusOption("Pending", row.approvedCount || 0, row.approverCount || 0);
  const sent = `Sent for approval on ${formatDateTime(row.sentOnUtc)}.`;
  return { ...option, description: [option.description, sent].filter(Boolean).join(" ") };
};

const awaitingYou = computed(() => props.data?.awaitingYouCount || 0);
const withOthers = computed(() => props.data?.withOthersCount || 0);

// An approver's own inbox opens on what is still theirs to decide; the tenant-wide one has no such filter.
const inboxRoute = computed(() => ({ name: "rems_approvals", query: props.seesTenant ? {} : { status: "Pending" } }));
const requestsRoute = computed(() => ({
  name: "rems_partner",
  query: { status: REMS_STATUS.PENDING_APPROVAL, ownership: props.ownership }
}));
</script>
