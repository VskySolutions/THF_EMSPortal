<template>
  <dashboard-widget-wrapper
    :widget-key="widgetKey"
    :title="seesTenant ? 'All Requests' : title"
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

    <div v-if="!data?.rows.length" class="text-grey-6 q-pa-md text-center">No drafts.</div>
    <q-list v-else separator>
      <work-request-row
        v-for="row in data.rows"
        :key="row.id"
        :number="row.remsNumber"
        :client-name="row.clientName"
        :client-name-suffix="row.clientNameSuffix"
        :to="{ name: 'rems_request', params: { id: row.id } }"
      >
        <app-option-badge :option="requestStatusOption(row)" />
      </work-request-row>
    </q-list>
  </dashboard-widget-wrapper>
</template>

<script setup>
import { computed } from "vue";
import DashboardWidgetWrapper from "components/dashboard/DashboardWidgetWrapper.vue";
import AppOptionBadge from "components/common/AppOptionBadge.vue";
import WorkRequestRow from "modules/dashboard/work/WorkRequestRow.vue";
import { useRemsMeta } from "modules/rems/useRemsMeta";
import { REMS_STATUS } from "modules/rems/remsStatus";

const props = defineProps({
  widgetKey: { type: String, default: "" },
  title: { type: String, default: "My Requests" },
  loading: { type: Boolean, default: false },
  error: { type: [String, null], default: null },
  collapsed: { type: Boolean, default: false },
  // { rows, total }: the five drafts touched last and how many drafts there are in all.
  data: { type: [Object, null], default: null },
  seesTenant: { type: Boolean, default: false },
  ownership: { type: String, default: "all" }
});
defineEmits(["retry", "update:collapsed"]);

const { requestStatusOption } = useRemsMeta();

// The list as the card counted it: drafts, in the same Created By Me / All view.
const listRoute = computed(() => ({
  name: "rems_partner",
  query: { status: REMS_STATUS.DRAFT, ownership: props.ownership }
}));
</script>
