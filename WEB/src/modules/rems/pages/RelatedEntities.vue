<template>
  <q-page padding>
    <app-list-header
      :breadcrumbs="[{ label: 'Home', icon: 'o_home', to: '/' }, { label: 'Related Entities' }]"
      :search="search"
      show-search
      :search-placeholder="`Search ${siteName} number, client or related client`"
      show-filters
      :filter-count="allChips.length"
      show-back
      @update:search="search = $event"
      @filters="filterOpen = true"
      @back="$router.back()"
    >
      <template #note>
        Submitted client forms that named somebody <strong>alongside</strong> the client — a spouse, a child
        or another individual on an individual's return, and the other businesses every other entity type
        declared. <strong>Parent &amp; Related Clients</strong> is the resulting linking; the status on each
        row is kept <strong>by hand</strong>, by whoever is chasing it. Nothing in the workflow moves it.
      </template>
    </app-list-header>

    <!-- No chip row: the quick-filter bar under the table's title says how many filters are on and clears them. -->
    <app-filter-drawer
      v-model="filterOpen" :chips="allChips" :show-chips="false" @remove="onRemoveFilter" @clear="onClearFilters"
    >
      <app-column-filters v-model="filters" :columns="filterableColumns" :loading="filtersLoading" />
      <!-- A server filter with no column of its own: the statuses live INSIDE the nested cell, one per
           related client, so there is no column for the drawer to hang a picker off. -->
      <app-select
        v-model="extras.relatedStatus"
        label="Related Client Status"
        :options="relatedEntityStatusOptions"
        clearable
        :dense="false"
      />
    </app-filter-drawer>

    <app-data-table
      page-key="rems-related-entities"
      row-key="remsId"
      title="Related entities"
      :rows="rows"
      :columns="columns"
      :loading="loading"
      :total-records="totalRecords"
      :pagination="pagination"
      default-sort-by="updatedOnUtc"
      :pinned-row-keys="pinnedRowKeys"
      :row-colours="rowColours"
      @request="onRequest"
      @refresh="load"
    >
      <!-- Counted shortcuts over the two filters: a click here IS the drawer's filter. -->
      <template #quick-filters>
        <quick-filter-bar :active-count="allChips.length" @clear="onClearFilters">
          <quick-filter-group
            v-model="extras.relatedStatus" label="Related Client Status" :options="relatedEntityStatusOptions"
            :counts="quickCounts?.relatedStatus"
          />
          <quick-filter-group
            v-model="filters.entityType" label="Entity Type" :options="entityTypeOptions"
            :counts="quickCounts?.entityType"
          />
        </quick-filter-bar>
      </template>

      <!-- The number opens the parent request, which is where the client's own answers are. -->
      <template #body-cell-remsNumber="cell">
        <q-td :props="cell">
          <!-- The pin the reader put on this row, beside the number rather than only on the button that set
               it: the button is at the far right and the reason the row is at the top is here. -->
          <entity-pinned-mark :pinned="isPinned(cell.row.remsId)" />
          <q-btn
            flat dense no-caps color="primary" class="text-weight-medium"
            :label="cell.row.remsNumber" :to="requestRoute(cell.row)"
          >
            <q-tooltip>Open the request</q-tooltip>
          </q-btn>
        </q-td>
      </template>

      <!-- Name over email. -->
      <template #body-cell-clientName="cell">
        <q-td :props="cell">
          <div class="text-weight-medium">
            <app-name-with-suffix :name="cell.row.clientName" :suffix="cell.row.clientNameSuffix" />
          </div>
          <div v-if="cell.row.clientEmail" class="text-caption text-primary ellipsis">
            <app-email :email="cell.row.clientEmail" />
          </div>
        </q-td>
      </template>

      <!-- A badge, not a word: the entity type is what decided which question this client was asked — an
           individual's "Spouse & More Individuals". -->
      <template #body-cell-entityType="cell">
        <q-td :props="cell">
          <app-option-badge :option="entityTypeOption(cell.row.entityType)" />
        </q-td>
      </template>

      <template #body-cell-submittedOnUtc="cell">
        <q-td :props="cell">{{ cell.row.submittedOnUtc ? fmt.formatDate(cell.row.submittedOnUtc) : "—" }}</q-td>
      </template>

      <!-- The column this list exists for. -->
      <template #body-cell-relatedClients="cell">
        <q-td :props="cell">
          <related-clients-cell
            :entity-type="cell.row.entityType"
            :parent="cell.row.parent"
            :rows="cell.row.relatedClients"
            :status-options="relatedEntityStatusOptions"
            :status-option="relatedEntityStatusOption"
            :saving-key="savingKey"
            :can-create="canCreateCop"
            @set-status="(child, status) => setStatus(cell.row, child, status)"
            @create-cop="(child) => createCop(cell.row, child)"
          />
        </q-td>
      </template>

      <!-- Where the PARENT request stands. -->
      <template #body-cell-requestStatus="cell">
        <q-td :props="cell">
          <app-option-badge :option="requestStatusOption(statusRow(cell.row))" />
        </q-td>
      </template>

      <template #body-cell-actions="cell">
        <q-td :props="cell">
          <!-- The same four actions a request carries on every other list: read it, work it (always Manage here),
               see what the client has been told, talk about it. -->
          <q-btn flat round dense color="primary" icon="o_visibility" :to="requestRoute(cell.row)">
            <q-tooltip>View</q-tooltip>
          </q-btn>
          <q-btn
            v-if="cell.row.canEdit"
            flat round dense color="primary" icon="o_edit_note" :to="editRoute(cell.row)"
          >
            <q-tooltip>Manage</q-tooltip>
          </q-btn>
          <!-- Every row here has a submitted form, so there is always a log to read, except on a request that
               reused the client's intake on file, which emailed nothing. -->
          <q-btn
            v-if="canReadEmailLog && !cell.row.intakeReused" type="a"
            flat round dense color="primary" icon="o_mark_email_read" @click.stop="openEmailLog(cell.row)"
          >
            <row-count-badge :count="emailCount(cell.row.remsId)" />
            <q-tooltip>{{ emailTip(cell.row.remsId) }}</q-tooltip>
          </q-btn>
          <q-btn type="a" flat round dense color="primary" icon="o_forum" @click.stop="openConversation(cell.row)">
            <row-count-badge :count="conversationCount(cell.row.remsId)" />
            <q-tooltip>{{ conversationTip(cell.row.remsId) }}</q-tooltip>
          </q-btn>
          <!-- The reader's own marks on this row, sitting with the actions rather than apart from them:
               everything before them acts on the REQUEST, and these two are private to whoever is looking. -->
          <entity-row-marks
            v-if="canMarkRows"
            :pinned="isPinned(cell.row.remsId)"
            :colour="colourOf(cell.row.remsId)"
            :palette="markPalette"
            :limit-reached="pinLimitReached"
            :limit="MAX_PINS_PER_TYPE"
            :busy="markBusyId === cell.row.remsId"
            @toggle-pin="togglePin(cell.row.remsId, cell.row.remsNumber)"
            @set-colour="applyColour(cell.row.remsId, $event, cell.row.remsNumber)"
          />
        </q-td>
      </template>

      <template #no-data>
        <div class="full-width column flex-center q-pa-xl text-grey-6">
          <q-icon name="o_account_tree" size="40px" class="q-mb-sm" />
          <div class="text-subtitle1 q-mb-xs">No related entities yet</div>
          <div>
            A request appears here once its client has sent their intake form back and named somebody
            alongside themselves.
          </div>
        </div>
      </template>
    </app-data-table>

    <conversation-dialog
      v-model="conversationOpen" :request-id="conversationId" :subtitle="conversationSubtitle"
      @update:model-value="(open) => !open && syncCounts()"
    />

    <!-- A sent reminder adds an email event and nothing else, but the row's Updated On is what this list
         shows of it, so it reloads on the way out. -->
    <email-log-dialog
      v-model="emailLogOpen" :rems-id="emailLogId" :subtitle="emailLogSubtitle" @sent="load"
      @update:model-value="(open) => !open && syncCounts()"
    />
  </q-page>
</template>

<script setup>
import AppEmail from "components/common/AppEmail.vue";
// Related Entities — the shared board of the clients a client brought with them.
import { ref, reactive, computed, watch, toRef, onMounted } from "vue";
import { ensureRemsOptionsLoaded } from "modules/rems/useRemsOptionCatalog";
import { REMS_STATUS } from "modules/rems/remsStatus";
import { debounce } from "quasar";
import { useRouter } from "vue-router";
import { remsApi, getApiErrorMessage, EntityType } from "services/api";
import { useNotify } from "composables/useNotify";
import { useSiteName } from "composables/useSiteName";
import { useListTable } from "composables/useListTable";
import { useColumnFilters } from "composables/useColumnFilters";
import { useFilterMemory } from "composables/useFilterMemory";
import { useDateFormat } from "composables/useDateFormat";
import { useAuditColumns } from "composables/useAuditColumns";
import { usePermissions, Permissions } from "composables/usePermissions";
import { useRowPersonalisation, MAX_PINS_PER_TYPE } from "composables/uf/useRowPersonalisation";
import { useRemsMeta } from "modules/rems/useRemsMeta";

import AppListHeader from "components/common/AppListHeader.vue";
import AppOptionBadge from "components/common/AppOptionBadge.vue";
import AppNameWithSuffix from "components/common/AppNameWithSuffix.vue";
import AppFilterDrawer from "components/common/AppFilterDrawer.vue";
import AppColumnFilters from "components/common/AppColumnFilters.vue";
import AppSelect from "components/common/AppSelect.vue";
import AppDataTable from "components/common/AppDataTable.vue";
import QuickFilterGroup from "components/common/QuickFilterGroup.vue";
import QuickFilterBar from "components/common/QuickFilterBar.vue";
import EntityPinnedMark from "components/universal/EntityPinnedMark.vue";
import EntityRowMarks from "components/universal/EntityRowMarks.vue";
import ConversationDialog from "modules/rems/components/ConversationDialog.vue";
import RowCountBadge from "modules/rems/components/RowCountBadge.vue";
import { useRemsRowCounts } from "modules/rems/useRemsRowCounts";
import EmailLogDialog from "modules/rems/components/EmailLogDialog.vue";
import RelatedClientsCell from "modules/rems/components/RelatedClientsCell.vue";

const notify = useNotify();
const router = useRouter();
const siteName = useSiteName();
const fmt = useDateFormat();
const auditColumns = useAuditColumns();
const {
  entityTypeLabel, entityTypeOption, entityTypeOptions, requestStatusOption, statusFilterOptions,
  relatedEntityStatusOption, relatedEntityStatusOptions
} = useRemsMeta();

// requestStatusOption reads a REQUEST shape (`status` + `assignedAdmin`); this list calls the first field
// `requestStatus`, because the request's stage is context on a row that is about its related clients.
const statusRow = (row) => ({ status: row?.requestStatus, assignedAdmin: row?.assignedAdmin });
// A draft, or a request still out with the client, is not on this list, so neither is offered as a filter.
const submittedStatusOptions = computed(() => statusFilterOptions.value
  .filter((o) => ![REMS_STATUS.DRAFT, REMS_STATUS.AWAITING_CUSTOMER].includes(o.value)));

// The Client filter offers the clients on the list — any of them at once.
const clientFilterOptions = ref([]);
const filtersLoading = ref(true);
onMounted(async () => {
  try {
    clientFilterOptions.value = ((await remsApi.relatedEntityClients()) || []).map((c) => ({ label: c.name, value: c.id }));
  } catch {
    // A filter nobody can populate simply stays empty; the list itself is unaffected.
  } finally {
    filtersLoading.value = false;
  }
});

// The REMS number and related clients' names are covered by the quick search; the client is a dropdown
// and every date column filters as a From/To range.
const columns = computed(() => [
  { name: "remsNumber", label: `${siteName.value} ID`, field: "remsNumber", align: "left", sortable: true, default: true },
  { name: "clientName", label: "Client Name", field: "clientName", align: "left", sortable: true, default: true, filterOptions: clientFilterOptions.value, filterMultiple: true },
  { name: "entityType", label: "Entity Type", field: (r) => entityTypeLabel(r.entityType), align: "left", sortable: true, default: true, filterOptions: entityTypeOptions.value },
  { name: "submittedOnUtc", label: "Submitted On", field: "submittedOnUtc", align: "left", sortable: true, default: true, filterType: "dateRange" },
  // Deliberately not sortable: it is a table, not a value. Related Clients below is the count of it, which
  // is what a reader would have wanted to sort on anyway.
  { name: "relatedClients", label: "Parent & Related Clients", field: "relatedClients", align: "left", default: true, sortable: false, filterable: false },
  { name: "relatedCount", label: "Related Clients", field: "relatedCount", align: "left", sortable: true, default: false, filterable: false },
  { name: "requestStatus", label: "Request Status", field: "requestStatus", align: "left", sortable: true, default: false, filterOptions: submittedStatusOptions.value },
  ...auditColumns({ dateRanges: true }),
  { name: "actions", label: "Actions", field: "actions", align: "left" }
]);

// The one server filter with no column to hang off — see the drawer. Kept in a reactive object so the
// chips, the reset and the watcher below each have a single thing to read.
const extras = reactive({ relatedStatus: "" });

// Everything the list is narrowed by, in the shape the API takes. Shared with the counts so the two can
// never drift.
const listFilters = () => {
  // The pickers are date-only and read in the tenant's zone; each column is a UTC instant, so both ends
  // become that day's real boundaries and "to" includes its own day.
  const submitted = rangeBounds("submittedOnUtc", fmt.zonedDayBoundaryUtc);
  const created = rangeBounds("createdOnUtc", fmt.zonedDayBoundaryUtc);
  const updated = rangeBounds("updatedOnUtc", fmt.zonedDayBoundaryUtc);
  return {
    search: search.value || undefined,
    remsNumber: filters.remsNumber?.trim() || undefined,
    entityType: filters.entityType || undefined,
    relatedStatus: extras.relatedStatus || undefined,
    clientPersonIds: filters.clientName?.length ? filters.clientName : undefined,
    requestStatus: filters.requestStatus || undefined,
    submittedFrom: submitted.from,
    submittedTo: submitted.to,
    createdFrom: created.from,
    createdTo: created.to,
    updatedFrom: updated.from,
    updatedTo: updated.to
  };
};

// ---- The counted shortcuts ----
const quickCounts = ref(null);
const refreshQuickCounts = async () => {
  try {
    quickCounts.value = await remsApi.relatedEntityQuickCounts(listFilters());
  } catch {
    // The buttons still work without their numbers; the list's own error toast is the one worth showing.
  }
};

const { rows, loading, totalRecords, search, filterOpen, pagination, load, onRequest } = useListTable({
  pageKey: "rems-related-entities",
  // The rows' codes are labelled from the option lists, so the table waits for both.
  ready: ensureRemsOptionsLoaded,
  fetcher: ({ page, limit, sortBy, descending }) => {
    // The counts ride along with every read of the list, so the buttons describe the list on screen.
    refreshQuickCounts();
    return remsApi.relatedEntities({ ...listFilters(), page, limit, sortBy, descending })
      .then((r) => ({ data: r?.data, total: r?.meta?.totalRecords }));
  },
  onError: (err) => notify.error(getApiErrorMessage(err))
});

// Server-side, like every other REMS list: the pager counts the whole filtered set, not the loaded page.
const {
  filters, filterableColumns, filterChips, removeFilter, clearFilters, rangeBounds
} = useColumnFilters(columns, rows, { server: true });

// How many messages and emails sit behind each row's icons: one read per page.
const { sync: syncCounts, conversationCount, emailCount, conversationTip, emailTip } = useRemsRowCounts();
watch(rows, (list) => syncCounts(list.map((r) => r.remsId)));
useFilterMemory("rems-related-entities", {
  relatedStatus: toRef(extras, "relatedStatus"), entityType: toRef(filters, "entityType")
});

// The column chips plus one for the standalone filter, so everything narrowing the list is visible in the
// same place and removable the same way.
const allChips = computed(() => {
  if (!extras.relatedStatus) return filterChips.value;
  const label = relatedEntityStatusOption(extras.relatedStatus).label;
  return [...filterChips.value, { key: "relatedStatus", label: `Related Client Status: ${label}` }];
});
const onRemoveFilter = (key) => {
  if (key === "relatedStatus") extras.relatedStatus = "";
  else removeFilter(key);
};
const onClearFilters = () => {
  clearFilters();
  extras.relatedStatus = "";
};

const reload = debounce(() => { pagination.value.page = 1; load(); }, 300);
watch([search, filters, extras], reload, { deep: true });

// ---- The reader's own marks on these rows ----
// A pin floats a row to the top and a colour tints it; both are stored per user and nobody else sees them.
const { has } = usePermissions();
const canMarkRows = computed(() => has(Permissions.RemsRequestsRead));

const {
  palette: markPalette, pinnedRowKeys, pinLimitReached, isPinned, togglePin,
  colours: rowColours, colourOf, applyColour, busyId: markBusyId, sync: syncMarks
} = useRowPersonalisation(EntityType.Rems);

// After every load, never per row: the colours come back for the whole page in one read, and the pins are
// the user's own small set, fetched once.
watch(rows, (list) => {
  if (canMarkRows.value) syncMarks(list.map((r) => r.remsId));
});

// ---- Moving a related client along ----
// The only write on this list.
const savingKey = ref("");
const setStatus = async (row, child, status) => {
  savingKey.value = `${child.kind}:${child.id}`;
  try {
    const updated = await remsApi.setRelatedEntityStatus(child.kind, child.id, status);
    // Patched in place rather than reloaded: the reader is looking at this row, and pulling the whole page
    // out from under them to change one badge loses their scroll position for nothing.
    Object.assign(child, updated);
    notify.success(`${child.name} is now ${relatedEntityStatusOption(updated.status).label}.`);
    // Unless the list is narrowed BY that status, in which case this row's membership genuinely turned on
    // what was just changed and leaving it on screen would be showing a row that no longer matches.
    if (extras.relatedStatus) await load();
  } catch (err) {
    notify.error(getApiErrorMessage(err));
    // The control is bound to the row, so it is already showing the old value again; what the reader
    // cannot know without a reload is whether somebody else changed it meanwhile.
    await load();
  } finally {
    savingKey.value = "";
  }
};

// ---- The request itself ----
// View and Edit are the same page on two paths — a record to read, or a form to change.
const requestRoute = (row) => ({ name: "rems_request", params: { id: row.remsId } });
const editRoute = (row) => ({ name: "rems_request_edit", params: { id: row.remsId } });

// ---- Create COP for a related client ----
// The new-request page seeds itself from the parent request and this row, and links the two on save,
// exactly as the form's own Create COP does; backing out leaves the row as it was.
const canCreateCop = computed(() => has(Permissions.RemsRequestsCreate));
const createCop = (row, child) => {
  router.push({ name: "rems_request_new", query: { from: row.remsId, entity: child.id } });
};

// ---- Email log ----
// Every intake-form email sent for this request and what the provider reported back.
const canReadEmailLog = computed(() => has(Permissions.RemsEmailLogRead));
const emailLogOpen = ref(false);
const emailLogId = ref(null);
const emailLogSubtitle = ref("");
const openEmailLog = (row) => {
  emailLogId.value = row.remsId;
  emailLogSubtitle.value = rowLabel(row);
  emailLogOpen.value = true;
};

// ---- Conversation ----
// The request's thread, the same one every other COP screen opens.
const conversationOpen = ref(false);
const conversationId = ref(null);
const conversationSubtitle = ref("");
const openConversation = (row) => {
  conversationId.value = row.remsId;
  conversationSubtitle.value = rowLabel(row);
  conversationOpen.value = true;
};

// How a request names itself in a dialog title bar — the same line on both, as on every other REMS list.
const rowLabel = (row) => [row.remsNumber, row.clientName].filter(Boolean).join(" — ");
</script>
