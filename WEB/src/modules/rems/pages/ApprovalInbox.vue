<template>
  <q-page padding>
    <app-list-header
      :breadcrumbs="[{ label: 'Home', icon: 'o_home', to: '/' }, { label: `${siteName} Approvals` }]"
      :search="search"
      show-search
      :search-placeholder="`Search ${siteName} number or client`"
      show-filters
      :filter-count="filterChips.length"
      show-back
      @update:search="search = $event"
      @filters="filterOpen = true"
      @back="$router.back()"
    >
      <template #note>
        <template v-if="wholeTenant">
          Every request of <strong>{{ siteName }}</strong> that has been routed for approval — pending,
          declined or approved — one row each, on the round it is on now.
        </template>
        <template v-else>
          The requests you are on that have been routed for approval — pending, declined or approved — one
          row each: the ones you approve, and the ones you raised, reviewed or look after as CSE.
        </template>
        <strong>Approval Status</strong> is where the whole request stands, and reads Approved only once
        every approver has signed; <strong>Your Decision</strong> is your own signature where you are one
        of them, and <strong>Approvals</strong> counts how many have signed so far.
        A task is decided only by the approver who holds it; a declined request is edited from here by
        whoever raised it.
        <template v-if="wholeTenant && canScopeTenant">To read another tenant's approvals, pick it in the tenant selector.</template>
      </template>
    </app-list-header>

    <!-- No chip row: the quick-filter bar under the table's title says how many filters are on and clears them. -->
    <app-filter-drawer
      v-model="filterOpen" :chips="filterChips" :show-chips="false" @remove="removeFilter" @clear="clearFilters"
    >
      <app-column-filters v-model="filters" :columns="filterableColumns" :loading="filtersLoading" />
    </app-filter-drawer>

    <!-- One row per request, keyed on the task that carries it: the reader's own where they hold one. -->
    <app-data-table
      :page-key="pageKey"
      row-key="taskId"
      :title="title"
      :rows="rows"
      :columns="columns"
      :loading="loading"
      :total-records="totalRecords"
      :pagination="pagination"
      default-sort-by="updatedOnUtc"
      @request="onRequest"
      @refresh="load"
      @row-click="(_, row) => openRow(row)"
    >
      <!-- Counted shortcuts over the two status filters: a click here IS the drawer's filter. -->
      <template #quick-filters>
        <quick-filter-bar :active-count="filterChips.length" @clear="clearFilters">
          <!-- An admin role only: the whole tenant, or the list they would read without the role. -->
          <quick-filter-group
            v-if="seesTenant" v-model="view" label="View" :options="VIEW_FILTERS" :counts="quickCounts?.view"
            :clearable="false"
          />
          <quick-filter-group
            v-model="filters.roundStatus" label="Approval Status" :options="roundQuick"
            :counts="quickCounts?.roundStatus"
          />
          <!-- The reader's own signature: narrows to the rows they are an approver on. -->
          <quick-filter-group
            v-model="filters.status" label="Your Decision" :options="decisionQuick" :counts="quickCounts?.status"
          />
        </quick-filter-bar>
      </template>

      <!-- Flagged only where it says something. -->
      <template #body-cell-remsNumber="cell">
        <q-td :props="cell">
          <div class="text-weight-medium">{{ cell.row.remsNumber || "—" }}</div>
          <div v-if="cell.row.roundNumber > 1" class="text-caption text-orange-9">Resubmitted</div>
        </q-td>
      </template>

      <!-- The particle in bold after the name: two clients called John Smith differ by nothing else. -->
      <template #body-cell-client="cell">
        <q-td :props="cell">
          <app-name-with-suffix :name="cell.row.clientName" :suffix="cell.row.clientNameSuffix" />
        </q-td>
      </template>

      <template #body-cell-roundStatus="cell">
        <q-td :props="cell">
          <app-option-badge :option="roundMeta(cell.row)" />
        </q-td>
      </template>

      <!-- The reader's OWN decision, named as theirs; blank on a row they are not an approver on. -->
      <template #body-cell-status="cell">
        <q-td :props="cell">
          <app-option-badge v-if="cell.row.isYours" :option="approvalStatusOption(cell.row.status)" />
          <template v-else>—</template>
        </q-td>
      </template>

      <!-- Where each approver on the round stands. -->
      <template #body-cell-approvers="cell">
        <q-td :props="cell">
          <div class="row items-center q-gutter-xs">
            <q-chip
              v-for="a in cell.row.approvers || []" :key="a.taskId" dense square size="sm"
              :style="decisionStyle(a.status)" :icon="approvalStatusOption(a.status).icon || undefined"
            >
              {{ a.approver?.name || "—" }}
              <q-tooltip :delay="300">{{ approverHint(a) }}</q-tooltip>
            </q-chip>
          </div>
        </q-td>
      </template>

      <!-- How far the whole ROUND has got, not just this task. -->
      <template #body-cell-approvals="cell">
        <q-td :props="cell">
          <div class="row items-center no-wrap">
            <!-- Grey until somebody has actually approved: green on a 0 reads as progress. -->
            <q-badge :color="cell.row.approvedCount ? 'positive' : 'grey-6'">
              <q-icon name="o_check" size="12px" class="q-mr-xs" />{{ cell.row.approvedCount || 0 }}
            </q-badge>
            <q-badge v-if="cell.row.rejectedCount" color="negative" class="q-ml-xs">
              <q-icon name="o_close" size="12px" class="q-mr-xs" />{{ cell.row.rejectedCount }}
            </q-badge>
            <span class="text-caption text-grey-7 q-ml-sm">of {{ cell.row.approverCount || 0 }}</span>
          </div>
          <q-tooltip>{{ progressHint(cell.row) }}</q-tooltip>
        </q-td>
      </template>

      <template #body-cell-sentOnUtc="cell">
        <q-td :props="cell">{{ fmt.formatDateTime(cell.row.sentOnUtc) }}</q-td>
      </template>

      <!-- Blank until the request is approved with a brand-new client to post; then the Maconomy customer
           number (when it got there on the tooltip), or a badge for the states on the way. -->
      <template #body-cell-maconomySync="cell">
        <q-td :props="cell">
          <q-badge v-if="syncedNumber(cell.row)" color="positive" text-color="white" class="text-weight-medium">
            <q-icon name="o_cloud_done" size="13px" class="q-mr-xs" />{{ syncedNumber(cell.row) }}
            <q-tooltip :delay="300">{{ syncedTooltip(cell.row) }}</q-tooltip>
          </q-badge>
          <maconomy-sync-chip v-else-if="cell.row.maconomySync" :sync="cell.row.maconomySync" />
          <template v-else>—</template>
        </q-td>
      </template>

      <!-- Whether the approved engagement has become a Maconomy job: the job number once it has, the state
           on the way otherwise. Blank until the request is approved. -->
      <template #body-cell-maconomyJobSync="cell">
        <q-td :props="cell">
          <maconomy-sync-chip v-if="cell.row.maconomyJobSync" kind="job" number-only :sync="cell.row.maconomyJobSync" />
          <template v-else>—</template>
        </q-td>
      </template>

      <template #body-cell-actions="cell">
        <q-td :props="cell">
          <!-- Routes, not click handlers, so middle-click and "open in new tab" work. View is everybody's; the
               second is for whoever's turn it is: Review to an approver, Edit to the initiator of a declined request. -->
          <q-btn flat round dense color="primary" icon="o_visibility" :to="viewRoute(cell.row)">
            <q-tooltip>View</q-tooltip>
          </q-btn>
          <q-btn v-if="opensTask(cell.row)" flat round dense color="primary" icon="o_fact_check" :to="taskRoute(cell.row)">
            <q-tooltip>{{ taskTip(cell.row) }}</q-tooltip>
          </q-btn>
          <q-btn v-if="cell.row.canEdit" flat round dense color="primary" icon="o_edit" :to="editRoute(cell.row)">
            <q-tooltip>Edit — rework the declined setup and resubmit it</q-tooltip>
          </q-btn>
          <!-- Sync now: post the approved client to Maconomy. Offered once the request is approved, while
               the client is not in Maconomy yet or the last attempt failed, and only with the sync on. -->
          <q-btn
            v-if="cell.row.maconomySync?.canSyncNow" type="a" flat round dense color="primary" icon="o_cloud_upload"
            :loading="syncingRems === cell.row.remsId" :disable="!!syncingRems" @click.stop="syncNow(cell.row)"
          >
            <q-tooltip>Sync now — post this client to Maconomy</q-tooltip>
          </q-btn>
          <!-- Sync job now: offered while the job sync is on and the request is approved without a job; blocked,
               with the reason, until the client is in Maconomy and a template job resolves. -->
          <q-btn
            v-if="cell.row.maconomyJobSync?.canSyncNow || cell.row.maconomyJobSync?.blockedReason" type="a"
            flat round dense color="primary" icon="o_work"
            :loading="syncingJobRems === cell.row.remsId" :disable="!cell.row.maconomyJobSync?.canSyncNow || !!syncingJobRems"
            @click.stop="syncJobNow(cell.row)"
          >
            <q-tooltip max-width="320px">
              {{ cell.row.maconomyJobSync?.canSyncNow ? "Sync job now — create this engagement's job in Maconomy" : cell.row.maconomyJobSync?.blockedReason }}
            </q-tooltip>
          </q-btn>
          <q-btn type="a" flat round dense color="primary" icon="o_forum" @click.stop="openConversation(cell.row)">
            <row-count-badge :count="conversationCount(cell.row.remsId)" />
            <q-tooltip>{{ conversationTip(cell.row.remsId) }}</q-tooltip>
          </q-btn>
        </q-td>
      </template>

      <template #no-data>
        <div class="full-width column flex-center q-pa-xl text-grey-6">
          <q-icon name="o_task_alt" size="40px" class="q-mb-sm" />
          <div class="text-subtitle1 q-mb-xs">No approvals</div>
          <div v-if="filterChips.length">Nothing matches the filters above — clear them to see the rest.</div>
          <div v-else-if="seesTenant">No request in this tenant has been routed for approval yet.</div>
          <div v-else>None of your requests has been routed for approval yet.</div>
        </div>
      </template>
    </app-data-table>

    <conversation-dialog
      v-model="conversationOpen" :request-id="conversationId" :subtitle="conversationSubtitle"
      @update:model-value="(open) => !open && syncCounts()"
    />
  </q-page>
</template>

<script setup>
// Approvals: every request that has been routed — pending, declined or approved — one row each. A reader
// sees the ones they are on (approver, initiator, reviewer, CSE); an admin role reads the whole tenant.
import { ref, computed, watch, toRef, onMounted } from "vue";
import { ensureRemsOptionsLoaded } from "modules/rems/useRemsOptionCatalog";
import { debounce } from "quasar";
import { useRouter, useRoute } from "vue-router";
import { remsApi, getApiErrorMessage } from "services/api";
import { useNotify } from "composables/useNotify";
import { useListTable } from "composables/useListTable";
import { useColumnFilters } from "composables/useColumnFilters";
import { useFilterMemory } from "composables/useFilterMemory";
import { useDateFormat } from "composables/useDateFormat";
import { useAuditColumns } from "composables/useAuditColumns";
import { useRemsMeta, REMS_ROUND_PARTIALLY_APPROVED } from "modules/rems/useRemsMeta";
import { REMS_STATUS } from "modules/rems/remsStatus";
import { useSiteName } from "composables/useSiteName";
import { useTenantScope } from "composables/useTenantScope";

import AppListHeader from "components/common/AppListHeader.vue";
import AppOptionBadge from "components/common/AppOptionBadge.vue";
import AppNameWithSuffix from "components/common/AppNameWithSuffix.vue";
import AppFilterDrawer from "components/common/AppFilterDrawer.vue";
import AppColumnFilters from "components/common/AppColumnFilters.vue";
import AppDataTable from "components/common/AppDataTable.vue";
import QuickFilterGroup from "components/common/QuickFilterGroup.vue";
import QuickFilterBar from "components/common/QuickFilterBar.vue";
import ConversationDialog from "modules/rems/components/ConversationDialog.vue";
import RowCountBadge from "modules/rems/components/RowCountBadge.vue";
import { useRemsRowCounts } from "modules/rems/useRemsRowCounts";
import MaconomySyncChip from "modules/rems/components/MaconomySyncChip.vue";
import { maconomySyncLabel, maconomyJobSyncLabel } from "modules/rems/maconomySync";
import { useMaconomyJobSync } from "modules/rems/useMaconomyJobSync";

const router = useRouter();
const route = useRoute();
const notify = useNotify();
const fmt = useDateFormat();
const auditColumns = useAuditColumns();
const {
  approvalStatusOption, approvalStatusFilterOptions, roundStatusOption, roundStatusFilterOptions, approverRoleLabel,
  seesAllRequests, departmentLabel, departmentOptions
} = useRemsMeta();

// Whose list this is: an admin role (Admin, Tenant Admin, Super Admin) reads every routed request in the
// tenant, and the API scopes the list the same way from the roles on the token.
const seesTenant = seesAllRequests;
// The tenant the rows belong to, named in the title: a Tenant Admin's own, or the one a Super Admin
// picked in the tenant selector. Named as the site is (the branding's name, else the tenant's).
const { canScopeTenant } = useTenantScope();
const siteName = useSiteName();
// An admin role's quick filter: the whole tenant, or only the requests they are on themselves.
const VIEW_FILTERS = [
  { label: "All", value: "all" },
  { label: "My Approvals", value: "mine" }
];
const view = ref("all");
const wholeTenant = computed(() => seesTenant.value && view.value !== "mine");
const title = computed(() => (wholeTenant.value ? `Approvals · ${siteName.value}` : "My Approvals"));
// The two scopes keep the separate column and page-size preferences they always had.
const pageKey = seesTenant.value ? "rems-approvals-tenant" : "rems-approvals";

// Where the whole ROUND stands, from the counts every row carries — the REMS.ApprovalRoundStatus value,
// which is "Partially Approved" while some but not all approvers have signed.
const roundMeta = (row) =>
  roundStatusOption(row?.roundStatus, row?.approvedCount || 0, row?.approverCount || 0);

// ---- Maconomy ----
// Declared BEFORE the columns: a column's field function reads these the moment the table is set up.
// The customer number once the client is in Maconomy (created or linked), else null.
const syncedNumber = (row) => {
  const s = row?.maconomySync;
  return s && (s.status === "synced" || s.status === "linked") && s.customerNumber ? s.customerNumber : null;
};
const syncedTooltip = (row) => {
  const when = row?.maconomySync?.syncedOnUtc;
  return when ? `Synced on ${fmt.formatDateTime(when)}` : "Synced";
};

// The CSE filter offers the CSEs on the caller's inbox: an approver may hold no REMS permission, so the
// tenant's CSE directory is not theirs to read.
const cseFilterOptions = ref([]);
// The Client filter likewise offers the clients on the inbox — any of them at once.
const clientFilterOptions = ref([]);
// And the Approvers filter the approvers on it, which narrows to the requests one approver is on.
const approverFilterOptions = ref([]);
const toOptions = (rows) => (rows || []).map((u) => ({ label: u.name, value: u.id }));
const filtersLoading = ref(true);
onMounted(async () => {
  try {
    const [cses, clients, approvers] = await Promise.all([
      remsApi.myApprovalCses(),
      remsApi.myApprovalClients(),
      remsApi.myApprovalApprovers()
    ]);
    cseFilterOptions.value = toOptions(cses);
    clientFilterOptions.value = toOptions(clients);
    approverFilterOptions.value = toOptions(approvers);
  } catch {
    // A filter nobody can populate simply stays empty; the list itself is unaffected.
  } finally {
    filtersLoading.value = false;
  }
});

// The REMS number is covered by the quick search; the client is a dropdown and date columns filter as
// From/To ranges. Computed: the CSE and client options arrive after the page does.
const columns = computed(() => [
  { name: "remsNumber", label: "Request ID", field: "remsNumber", align: "left", sortable: true, default: true },
  { name: "client", label: "Client", field: "clientName", align: "left", sortable: true, default: true, filterOptions: clientFilterOptions.value, filterMultiple: true },
  { name: "department", label: "Department", field: (r) => (r.department ? departmentLabel(r.department) : "—"), align: "left", sortable: true, default: true, filterOptions: departmentOptions.value },
  // On by default: an approver deciding on a round needs to know who to ask about it, and the CSE is that
  // person.
  { name: "cse", label: "CSE", field: (r) => r.cse?.name || "—", userId: (r) => r.cse?.id, align: "left", sortable: true, default: true, filterOptions: cseFilterOptions.value },
  // Whether the approved client has reached Maconomy; Sync now sits in the Actions column beside it.
  { name: "maconomySync", label: "Maconomy Client", field: (r) => syncedNumber(r) || maconomySyncLabel(r.maconomySync?.status), align: "left", sortable: false, default: true, filterable: false },
  // The engagement as a Maconomy job, once approved; Sync job now sits in the Actions column beside it.
  { name: "maconomyJobSync", label: "Maconomy Engagement", field: (r) => r.maconomyJobSync?.jobNumber || maconomyJobSyncLabel(r.maconomyJobSync?.status), align: "left", sortable: false, default: true, filterable: false },
  // The REQUEST's approval, shown by default — it is the answer to "where does this stand?", which the
  // reader's own decision below is not.
  {
    name: "roundStatus",
    label: "Approval Status",
    field: (r) => roundMeta(r).label,
    align: "left",
    sortable: true,
    default: true,
    filterOptions: roundStatusFilterOptions.value
  },
  // Whose signature, said in the heading; blank where the reader is not an approver on the row. Not
  // sortable: a row not carried by the reader's task has no decision to order by.
  { name: "status", label: "Your Decision", field: (r) => (r.isYours ? r.status : "—"), align: "left", sortable: false, default: true, filterOptions: approvalStatusFilterOptions.value },
  // Not sortable: how much of the round is outstanding is counted from the tasks loaded with each row.
  {
    name: "approvals",
    label: "Approvals",
    field: (r) => (r.approverCount || 0) - (r.approvedCount || 0),
    align: "left",
    sortable: true,
    default: true,
    filterable: false
  },
  // Everything from here to Actions is off until switched on from the column settings.
  // Everyone on the round and where they stand. Not sortable: a row has several.
  { name: "approvers", label: "Approvers", field: (r) => (r.approvers || []).map((a) => a.approver?.name).filter(Boolean).join(", "), align: "left", sortable: false, default: false, filterOptions: approverFilterOptions.value },
  { name: "sentOnUtc", label: "Sent", field: "sentOnUtc", align: "left", sortable: true, default: false, filterType: "dateRange" },
  // The reader's own decision where the row is theirs, else when its round closed: not one thing to order by.
  { name: "decidedOnUtc", label: "Decided", field: (r) => (r.decidedOnUtc ? fmt.formatDateTime(r.decidedOnUtc) : "—"), align: "left", sortable: false, default: false, filterType: "dateRange" },
  ...auditColumns({ dateRanges: true }).map((c) => ({ ...c, default: false })),
  { name: "actions", label: "Actions", field: "actions", align: "left" }
]);

// Everything the list is narrowed by, in the shape the API takes (paged and filtered server-side).
// Shared with the counts so the two never drift.
const listFilters = () => {
  // The pickers are date-only and read in the tenant's zone; each column is a UTC instant, so both ends
  // become that day's real boundaries and "to" includes its own day.
  const sent = rangeBounds("sentOnUtc", fmt.zonedDayBoundaryUtc);
  const decided = rangeBounds("decidedOnUtc", fmt.zonedDayBoundaryUtc);
  const created = rangeBounds("createdOnUtc", fmt.zonedDayBoundaryUtc);
  const updated = rangeBounds("updatedOnUtc", fmt.zonedDayBoundaryUtc);
  return {
    search: search.value || undefined,
    remsNumber: filters.remsNumber?.trim() || undefined,
    status: filters.status || undefined,
    roundStatus: filters.roundStatus || undefined,
    cseUserId: filters.cse || undefined,
    department: filters.department || undefined,
    approverUserId: filters.approvers || undefined,
    clientPersonIds: filters.client?.length ? filters.client : undefined,
    sentFrom: sent.from,
    sentTo: sent.to,
    decidedFrom: decided.from,
    decidedTo: decided.to,
    createdFrom: created.from,
    createdTo: created.to,
    updatedFrom: updated.from,
    updatedTo: updated.to,
    view: seesTenant.value ? view.value : undefined
  };
};

// ---- The counted shortcuts ----
const quickCounts = ref(null);
const refreshQuickCounts = async () => {
  try {
    quickCounts.value = await remsApi.myApprovalQuickCounts(listFilters());
  } catch {
    // The buttons still work without their numbers; the list's own error toast is the one worth showing.
  }
};
const pickOptions = (options, values) => values.map((v) => options.find((o) => o.value === v)).filter(Boolean);
const roundQuick = computed(() => pickOptions(
  roundStatusFilterOptions.value, ["Pending", REMS_ROUND_PARTIALLY_APPROVED, "Approved", "Rejected"]));
const decisionQuick = computed(() => pickOptions(approvalStatusFilterOptions.value, ["Pending", "Approved"]));

const { rows, loading, totalRecords, search, filterOpen, pagination, load, onRequest } = useListTable({
  pageKey,
  // The rows' codes are labelled from the option lists, so the table waits for both.
  ready: ensureRemsOptionsLoaded,
  fetcher: ({ page, limit, sortBy, descending }) => {
    // The counts ride along with every read of the list, so the buttons describe the list on screen.
    refreshQuickCounts();
    return remsApi.myApprovalTasks({ ...listFilters(), page, limit, sortBy, descending })
      .then((r) => ({ data: r?.data, total: r?.meta?.totalRecords }));
  },
  onError: (err) => notify.error(getApiErrorMessage(err))
});

const {
  filters, filterableColumns, filterChips, removeFilter, clearFilters, rangeBounds
} = useColumnFilters(columns, rows, { server: true });

// How many messages and emails sit behind each row's icons: one read per page.
const { sync: syncCounts, conversationCount, conversationTip } = useRemsRowCounts();
watch(rows, (list) => syncCounts(list.map((r) => r.remsId)));
useFilterMemory(pageKey, { roundStatus: toRef(filters, "roundStatus"), status: toRef(filters, "status") });
// The dashboard's Approvals link asks for the reader's undecided tasks, over what was remembered.
if (route.query.status) {
  filters.status = route.query.status;
  filters.roundStatus = null;
}
const reload = debounce(() => { pagination.value.page = 1; load(); }, 300);
watch([search, filters, view], reload, { deep: true });

// Round progress. A rejection ENDS the round, so the undecided tasks never decide — "awaiting" is only
// meaningful while the round is still open, and the counts must not imply otherwise.
const pendingOf = (row) => Math.max(0, (row.approverCount || 0) - (row.approvedCount || 0) - (row.rejectedCount || 0));

const progressHint = (row) => {
  const parts = [`${row.approvedCount || 0} of ${row.approverCount || 0} approved`];
  if (row.rejectedCount > 0) parts.push(`${row.rejectedCount} rejected — no further approvals needed`);
  else if (pendingOf(row) > 0) parts.push(`${pendingOf(row)} still to decide`);
  return parts.join(" · ");
};

// One approver's chip on a request row: the decision's own colours, the role and the date on the tooltip.
const decisionStyle = (status) => {
  const option = approvalStatusOption(status);
  return { backgroundColor: option.backgroundColor || "#9e9e9e", color: option.textColor || "#ffffff" };
};
const approverHint = (a) => {
  const decided = a.decidedOnUtc ? ` on ${fmt.formatDateTime(a.decidedOnUtc)}` : "";
  return `${approverRoleLabel(a.role)} — ${approvalStatusOption(a.status).label}${decided}`;
};

const taskRoute = (row) => ({ name: "rems_approval_task", params: { taskId: row.taskId } });
// The request itself, read-only, on one page.
const viewRoute = (row) => ({ name: "rems_request", params: { id: row.remsId } });
// A declined request, opened as the form by whoever reworks it.
const editRoute = (row) => ({ name: "rems_request_edit", params: { id: row.remsId } });
// The task opens for the approver who holds it, and read-only for an admin role; anybody else on the
// request reads the request itself.
const opensTask = (row) => row.isYours || seesTenant.value;
const taskTip = (row) => {
  if (!row.isYours) return "Open the task";
  return row.status === "Pending" && row.requestStatus === REMS_STATUS.PENDING_APPROVAL
    ? "Review and decide"
    : "Open your task";
};
// Still a push for the ROW click, which has nowhere to hang an href.
const openRow = (row) => router.push(opensTask(row) ? taskRoute(row) : viewRoute(row));

// ---- Sync now ----
// One attempt, inline. A failed post is a result with a reason; only a refusal throws. The list is re-read either way.
const syncingRems = ref(null);
const syncNow = async (row) => {
  syncingRems.value = row.remsId;
  try {
    const result = await remsApi.maconomySyncNow(row.remsId);
    if (result?.status === "failed") {
      notify.error(`${row.remsNumber}: Maconomy sync failed. ${result.failureReason || ""}`.trim());
    } else if (result?.status === "linked") {
      notify.success(`${row.remsNumber}: linked to the existing Maconomy client ${result.customerNumber}.`);
    } else {
      notify.success(`${row.remsNumber}: Maconomy client ${result?.customerNumber} created.`);
    }
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    syncingRems.value = null;
    load();
  }
};

// Sync job now: the engagement posted to Maconomy as a job, with a confirmation naming what is sent.
const { syncingJobRems, syncJobNow } = useMaconomyJobSync({ afterwards: () => load() });

// ---- Conversation ----
// The request's thread, the same one the task detail shows, so a question can be raised from the list.
const conversationOpen = ref(false);
const conversationId = ref(null);
const conversationSubtitle = ref("");
const openConversation = (row) => {
  conversationId.value = row.remsId;
  conversationSubtitle.value = `${row.remsNumber} — ${row.clientName || ""}`.trim();
  conversationOpen.value = true;
};
</script>
