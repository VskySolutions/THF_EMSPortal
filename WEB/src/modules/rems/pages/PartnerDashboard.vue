<template>
  <q-page padding>
    <acting-as-banner />

    <app-list-header
      :breadcrumbs="[{ label: 'Home', icon: 'o_home', to: '/' }, { label: 'My Requests' }]"
      :search="search"
      show-search
      search-placeholder="Search client name"
      show-filters
      :filter-count="allChips.length"
      :show-add="canCreate"
      :add-label="`New ${siteName} Request`"
      show-back
      @update:search="search = $event"
      @filters="filterOpen = true"
      @add="openCreate"
      @back="$router.back()"
    />

    <!-- No chip row: the quick-filter bar under the table's title says how many filters are on and clears them. -->
    <app-filter-drawer
      v-model="filterOpen" :chips="allChips" :show-chips="false" @remove="onRemoveFilter" @clear="onClearFilters"
    >
      <app-column-filters v-model="filters" :columns="filterableColumns" />
      <!-- A server filter with no column of its own: contact matches email or mobile at once, which no
           single column stands for. -->
      <app-text-field v-model="extras.contact" label="Contact (email or mobile)" clearable :dense="false" />
      <q-toggle
        v-if="canManageDeleted" v-model="showDeleted" label="Show deleted?" dense class="q-mt-md"
      />
    </app-filter-drawer>

    <app-data-table
      page-key="rems-partner"
      row-key="id"
      :title="`My ${siteName} requests`"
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
      <!-- The admins' second reading of this list first, on the row of counted shortcuts where COP Review
           keeps its own pair; then the shortcuts over the Status and COP State filters, each of which IS
           the drawer's filter. -->
      <template #quick-filters>
        <quick-filter-bar :active-count="allChips.length" @clear="onClearFilters">
          <quick-filter-group
            v-if="isRemsAdmin" v-model="ownership" label="View" :options="OWNERSHIP_FILTERS"
            :counts="quickCounts?.ownership" :clearable="false"
          />
          <quick-filter-group
            v-model="filters.status" label="Status" :options="statusQuick" :counts="quickCounts?.status"
          />
          <quick-filter-group
            v-model="filters.emsFormState" label="COP" :options="emsQuick" :counts="quickCounts?.emsFormState"
          />
        </quick-filter-bar>
      </template>

      <!-- The pin the reader put on this row, beside the number rather than only on the button that set it:
           the button is at the far right and the reason the row is at the top is here. -->
      <template #body-cell-remsNumber="cell">
        <q-td :props="cell">
          <entity-pinned-mark :pinned="isPinned(cell.row.id)" />
          {{ cell.row.remsNumber }}
        </q-td>
      </template>

      <!-- The particle after the name and in bold: a column of "John Smith" rows is told apart by the "Jr."
           and the "III" alone. -->
      <template #body-cell-clientName="cell">
        <q-td :props="cell">
          <app-name-with-suffix :name="cell.row.clientName" :suffix="cell.row.clientNameSuffix" />
        </q-td>
      </template>

      <!-- No icon per row — a column of them is noise — but the explanation is still a hover away. -->
      <template #body-cell-type="cell">
        <q-td :props="cell">
          {{ typeLabel(cell.row.type) }}
          <q-tooltip v-if="typeHint(cell.row.type)" max-width="320px" :delay="300">
            {{ typeHint(cell.row.type) }}
          </q-tooltip>
        </q-td>
      </template>

      <!-- The stage, and what that stage means — the tooltip is the status option's own Description,
           maintained in Administration → Option Sets. -->
      <template #body-cell-status="cell">
        <q-td :props="cell">
          <app-option-badge :option="requestStatusOption(cell.row)" />
        </q-td>
      </template>

      <template #body-cell-emsFormState="cell">
        <q-td :props="cell">
          <app-option-badge :option="formStatusOption(cell.row.emsFormState)" />
        </q-td>
      </template>

      <!-- Whether the client has been posted to Maconomy. Blank for a request whose client is not posted:
           an existing client, one picked from Maconomy, or a request not yet approved. -->
      <template #body-cell-maconomySync="cell">
        <q-td :props="cell">
          <maconomy-sync-chip v-if="cell.row.maconomySync" :sync="cell.row.maconomySync" />
          <template v-else>—</template>
        </q-td>
      </template>

      <!-- Whether the approved engagement has become a Maconomy job. Blank until the request is approved;
           read-only here, since Sync job now lives on the Approvals list and COP Review. -->
      <template #body-cell-maconomyJobSync="cell">
        <q-td :props="cell">
          <maconomy-sync-chip v-if="cell.row.maconomyJobSync" kind="job" number-only :sync="cell.row.maconomyJobSync" />
          <template v-else>—</template>
        </q-td>
      </template>

      <!-- What kind of entity the client is, as the badge Related Entities draws for the same value — the
           tenant's word for it in the tenant's colour, rather than the stored code. -->
      <template #body-cell-entityType="cell">
        <q-td :props="cell">
          <app-option-badge v-if="cell.row.entityType" :option="entityTypeOption(cell.row.entityType)" />
          <template v-else>—</template>
        </q-td>
      </template>

      <template #body-cell-actions="cell">
        <q-td :props="cell">
          <!-- Two pages. View reads the whole request on one page and is everybody's; the other opens it as
               the form, with every move in its header — Edit to the initiator, Manage to an admin. -->
          <q-btn flat round dense color="primary" icon="o_visibility" :to="viewRoute(cell.row)">
            <q-tooltip>View</q-tooltip>
          </q-btn>
          <q-btn
            v-if="cell.row.actions?.canEdit"
            flat round dense color="primary" :icon="workAction.icon" :to="editRoute(cell.row)"
          >
            <q-tooltip>{{ workAction.label }}</q-tooltip>
          </q-btn>
          <!-- Copy: a new draft for the same client with the setup carried over and the tax card blank. -->
          <q-btn
            v-if="cell.row.actions?.canCopy" type="a"
            flat round dense color="primary" icon="o_file_copy"
            :loading="copying === cell.row.id" @click.stop="copyRequest(cell.row)"
          >
            <q-tooltip>Copy — a new request for the same client with this engagement setup carried over</q-tooltip>
          </q-btn>
          <!-- What has been emailed to the client about this request, and the way to chase them again. -->
          <q-btn
            v-if="canReadEmailLog && emsFormActivity(cell.row)" type="a"
            flat round dense color="primary" icon="o_mark_email_read" @click="openEmailLog(cell.row)"
          >
            <row-count-badge :count="emailCount(cell.row.id)" />
            <q-tooltip>{{ emailTip(cell.row.id) }}</q-tooltip>
          </q-btn>
          <q-btn type="a" flat round dense color="primary" icon="o_forum" @click="openConversation(cell.row)">
            <row-count-badge :count="conversationCount(cell.row.id)" />
            <q-tooltip>{{ conversationTip(cell.row.id) }}</q-tooltip>
          </q-btn>
          <!-- The reader's own marks on this row, sitting with the actions rather than apart from them:
               everything before them acts on the REQUEST, and these two are private to whoever is looking. -->
          <entity-row-marks
            v-if="canMarkRows"
            :pinned="isPinned(cell.row.id)"
            :colour="colourOf(cell.row.id)"
            :palette="markPalette"
            :limit-reached="pinLimitReached"
            :limit="MAX_PINS_PER_TYPE"
            :busy="markBusyId === cell.row.id"
            @toggle-pin="togglePin(cell.row.id, cell.row.remsNumber)"
            @set-colour="applyColour(cell.row.id, $event, cell.row.remsNumber)"
          />
          <!-- Delete: drafts only, and the server says whose (the owner's, or any for a Tenant Admin).
               Last on the row, as on every list: View…, Email log, Conversation, Colour, Pin, Delete. -->
          <q-btn
            v-if="cell.row.actions?.canDelete" type="a"
            flat round dense color="negative" icon="o_delete"
            :loading="deleting === cell.row.id" @click.stop="deleteDraft(cell.row)"
          >
            <q-tooltip>Delete draft</q-tooltip>
          </q-btn>
        </q-td>
      </template>

      <template #no-data>
        <div class="full-width column flex-center q-pa-xl text-grey-6">
          <q-icon name="o_assignment" size="40px" class="q-mb-sm" />
          <div class="text-subtitle1 q-mb-xs">No {{ siteName }} requests yet</div>
          <div class="q-mb-md">
            {{ isRemsAdmin && ownership === "mine"
              ? "Create your first request, or switch to All to see everybody else's."
              : "Create your first request to start onboarding a client." }}
          </div>
          <q-btn v-if="canCreate" unelevated no-caps color="primary" icon="o_add" :label="`New ${siteName} Request`" @click="openCreate" />
        </div>
      </template>
    </app-data-table>

    <deleted-records-panel
      v-if="canManageDeleted" :entity-type="EntityType.Rems" :show="showDeleted" @restored="load"
    />

    <conversation-dialog
      v-model="conversationOpen" :request-id="conversationId" :subtitle="conversationSubtitle"
      @update:model-value="(open) => !open && syncCounts()"
    />

    <!-- A sent reminder adds an email event and nothing else, but the row's COP State and Updated On are
         what the list shows of it, so it reloads on the way out. -->
    <email-log-dialog
      v-model="emailLogOpen" :rems-id="emailLogId" :subtitle="emailLogSubtitle" @sent="load"
      @update:model-value="(open) => !open && syncCounts()"
    />
  </q-page>
</template>

<script setup>
import { formatPhone } from "utils/phoneNumber";
import { ref, reactive, computed, watch, toRef, onMounted } from "vue";
import { debounce } from "quasar";
import { useRouter, useRoute } from "vue-router";
import { remsApi, getApiErrorMessage, EntityType } from "services/api";
import { useAuthStore } from "stores/auth";
import { useSiteName } from "composables/useSiteName";
import { usePermissions, Permissions } from "composables/usePermissions";
import { useConfirm } from "composables/useConfirm";
import { useNotify } from "composables/useNotify";
import { useListTable } from "composables/useListTable";
import { useColumnFilters } from "composables/useColumnFilters";
import { useFilterMemory } from "composables/useFilterMemory";
import { useDeletedRecords } from "composables/useDeletedRecords";
import { useDateFormat } from "composables/useDateFormat";
import { useAuditColumns } from "composables/useAuditColumns";
import { useRowPersonalisation, MAX_PINS_PER_TYPE } from "composables/uf/useRowPersonalisation";
import { useRemsMeta, REMS_SEAT_ROLES, REMS_STATUS_WAITING_FOR_PICKUP } from "modules/rems/useRemsMeta";
import { REMS_STATUS } from "modules/rems/remsStatus";

import AppListHeader from "components/common/AppListHeader.vue";
import AppOptionBadge from "components/common/AppOptionBadge.vue";
import AppNameWithSuffix from "components/common/AppNameWithSuffix.vue";
import ActingAsBanner from "modules/rems/components/ActingAsBanner.vue";
import MaconomySyncChip from "modules/rems/components/MaconomySyncChip.vue";
import { maconomySyncLabel, maconomyJobSyncLabel } from "modules/rems/maconomySync";
import AppFilterDrawer from "components/common/AppFilterDrawer.vue";
import AppColumnFilters from "components/common/AppColumnFilters.vue";
import AppTextField from "components/common/AppTextField.vue";
import AppDataTable from "components/common/AppDataTable.vue";
import QuickFilterGroup from "components/common/QuickFilterGroup.vue";
import QuickFilterBar from "components/common/QuickFilterBar.vue";
import DeletedRecordsPanel from "components/universal/DeletedRecordsPanel.vue";
import EntityPinnedMark from "components/universal/EntityPinnedMark.vue";
import EntityRowMarks from "components/universal/EntityRowMarks.vue";
import ConversationDialog from "modules/rems/components/ConversationDialog.vue";
import RowCountBadge from "modules/rems/components/RowCountBadge.vue";
import { useRemsRowCounts } from "modules/rems/useRemsRowCounts";
import EmailLogDialog from "modules/rems/components/EmailLogDialog.vue";

const router = useRouter();
const route = useRoute();
const siteName = useSiteName();
const auth = useAuthStore();
const { showDeleted, canManageDeleted } = useDeletedRecords();
const notify = useNotify();
const { confirm } = useConfirm();
const { has } = usePermissions();
const fmt = useDateFormat();
const auditColumns = useAuditColumns();
// The *Option helpers hand back the whole value — label, description, colour, icon — which is what
// AppOptionBadge renders. submissionStateLabel is the label-only form.
const {
  typeLabel, typeHint, requestStatusOption, formStatusOption, submissionStateLabel, emsFormActivity,
  entityTypeLabel, entityTypeOption, entityTypeOptions, statusFilterOptions, formStateFilterOptions,
  submissionStateFilterOptions, typeOptions, workAction, departmentLabel, departmentOptions
} = useRemsMeta();

const canCreate = computed(() => has(Permissions.RemsRequestsCreate));
const canReadEmailLog = computed(() => has(Permissions.RemsEmailLogRead));

// Who gets the two views: the roles the API shows the whole tenant's requests to.
const isRemsAdmin = computed(() =>
  ["SuperAdmin", "TenantAdmin", "Admin"].some((role) => auth.roles.includes(role)));

// Which of the two readings of this list is on screen.
const OWNERSHIP_FILTERS = [
  { label: "Created By Me", value: "mine" },
  { label: "All", value: "all" }
];
const ownership = ref("mine");

// The Assigned Admin filter needs the admin list, so it is offered only to callers who may read it —
// which is the same right as reading requests.
const canSeeAdmins = computed(() => has(Permissions.RemsRequestsRead));
const adminFilterOptions = ref([]);
// The CSE filter offers the same people the request form's CSE picker does: whoever holds the role.
const cseFilterOptions = ref([]);
// The Client filter offers the clients on the list — any of them at once — to everyone, unlike the two
// people lists above.
const clientFilterOptions = ref([]);
const toOptions = (rows) => (rows || []).map((a) => ({ label: a.name, value: a.id }));
onMounted(async () => {
  try {
    clientFilterOptions.value = toOptions(await remsApi.requestClients({ scope: "partner" }));
  } catch {
    // A filter nobody can populate simply stays empty; the list itself is unaffected.
  }
  if (!canSeeAdmins.value) return;
  try {
    const [admins, cses] = await Promise.all([remsApi.admins(), remsApi.admins(REMS_SEAT_ROLES.CSE)]);
    adminFilterOptions.value = toOptions(admins);
    cseFilterOptions.value = toOptions(cses);
  } catch {
    // A filter nobody can populate simply stays empty; the list itself is unaffected, and the table's
    // own error toast is the one worth showing.
  }
});

// Ordered as the list reads: what the request is, then who it is for, then where it has got to, then the
// trail behind it.
const columns = computed(() => [
  { name: "remsNumber", label: "Request ID", field: "remsNumber", align: "left", sortable: true, default: true },
  { name: "type", label: "Type", field: "type", align: "left", sortable: true, default: true, filterOptions: typeOptions.value },
  { name: "clientName", label: "Client", field: "clientName", align: "left", sortable: true, default: true, filterOptions: clientFilterOptions.value, filterMultiple: true },
  { name: "status", label: "Status", field: "status", align: "left", sortable: true, default: true, filterOptions: statusFilterOptions.value },
  // Only offered to callers who may read the admin list; without it the picker would be empty, which
  // reads as "nobody is assigned" rather than "you cannot see who is".
  {
    name: "assignedAdmin",
    label: "Assigned Admin",
    // Says which of the two silences an empty cell is: nobody has taken the request yet, versus there
    // being no admin stage in sight because it is still with its initiator or the client.
    field: (r) => r.assignedAdmin?.name || (r.status === REMS_STATUS.ADMIN_REVIEW ? "Waiting for pickup" : "—"),
    userId: (r) => r.assignedAdmin?.id,
    align: "left",
    sortable: true,
    default: true,
    ...(canSeeAdmins.value ? { filterOptions: adminFilterOptions.value } : { filterable: false })
  },
  // On by default. The CSE is who to ask about a request, and every list that shows a request now says
  // so without the reader opening it.
  {
    name: "cse",
    label: "CSE",
    field: (r) => r.cse?.name || "—",
    userId: (r) => r.cse?.id,
    align: "left",
    sortable: true,
    default: true,
    ...(canSeeAdmins.value ? { filterOptions: cseFilterOptions.value } : { filterable: false })
  },
  // Blank until the engagement setup names one.
  { name: "department", label: "Department", field: (r) => (r.department ? departmentLabel(r.department) : "—"), align: "left", sortable: true, default: true, filterOptions: departmentOptions.value },
  { name: "emsFormState", label: "COP State", field: "emsFormState", align: "left", sortable: true, default: true, filterOptions: formStateFilterOptions.value },
  { name: "maconomySync", label: "Maconomy Client", field: (r) => maconomySyncLabel(r.maconomySync?.status), align: "left", sortable: true, default: true, filterable: false },
  { name: "maconomyJobSync", label: "Maconomy Engagement", field: (r) => r.maconomyJobSync?.jobNumber || maconomyJobSyncLabel(r.maconomyJobSync?.status), align: "left", sortable: false, default: true, filterable: false },
  // Off by default, but every field the row carries is offered in the Columns menu rather than being
  // unreachable.
  { name: "customerEmail", label: "Client Email", field: (r) => r.customerEmail || "—", align: "left", sortable: true, default: false, filterable: false },
  { name: "customerMobileNumber", label: "Client Phone Number", field: (r) => formatPhone(r.customerMobileNumber) || "—", align: "left", sortable: true, default: false, filterable: false },
  // The cell draws the badge; the field is the LABEL so the column reads as its wording rather than as
  // the stored code (`not_for_profit`) wherever the field is what is read.
  { name: "entityType", label: "Entity Type", field: (r) => entityTypeLabel(r.entityType), align: "left", sortable: true, default: false, filterOptions: entityTypeOptions.value },
  { name: "clientSubmissionState", label: "Client Submission", field: (r) => submissionStateLabel(r.clientSubmissionState), align: "left", sortable: true, default: false, filterOptions: submissionStateFilterOptions.value },
  // All four from the shared set: Updated By / Updated On visible and last, the created pair a click
  // away. The two dates filter as From/To ranges; the two names do not.
  ...auditColumns({ dateRanges: true }),
  { name: "actions", label: "Actions", field: "actions", align: "left" }
]);

// The one server filter with no column to hang off. Kept in a reactive object so the chips, the reset
// and the watcher below each have a single thing to read.
const extras = reactive({ contact: "" });

// Everything the list is narrowed by, in the shape the API takes. Shared with the counts so the two can
// never drift.
const listFilters = () => {
  // The pickers are date-only and read in the tenant's zone; the columns they filter are UTC instants, so
  // both ends become that day's real boundaries and "to" includes its own day.
  const created = rangeBounds("createdOnUtc", fmt.zonedDayBoundaryUtc);
  const updated = rangeBounds("updatedOnUtc", fmt.zonedDayBoundaryUtc);
  return {
    scope: "partner",
    // Only the admins choose.
    ownership: isRemsAdmin.value ? ownership.value : "all",
    clientName: search.value || undefined,
    remsNumber: filters.remsNumber?.trim() || undefined,
    clientPersonIds: filters.clientName?.length ? filters.clientName : undefined,
    status: filters.status || undefined,
    type: filters.type || undefined,
    assignedAdminUserId: filters.assignedAdmin || undefined,
    cseUserId: filters.cse || undefined,
    department: filters.department || undefined,
    emsFormState: filters.emsFormState || undefined,
    entityType: filters.entityType || undefined,
    clientSubmissionState: filters.clientSubmissionState || undefined,
    contact: extras.contact || undefined,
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
    quickCounts.value = await remsApi.quickCounts(listFilters());
  } catch {
    // The buttons still work without their numbers; the list's own error toast is the one worth showing.
  }
};
const pickOptions = (options, values) => values.map((v) => options.find((o) => o.value === v)).filter(Boolean);
const statusQuick = computed(() => pickOptions(
  statusFilterOptions.value, [REMS_STATUS.DRAFT, REMS_STATUS.AWAITING_CUSTOMER, REMS_STATUS_WAITING_FOR_PICKUP]));
const emsQuick = computed(() => pickOptions(formStateFilterOptions.value, ["Sent", "Submitted"]));

const { rows, loading, totalRecords, search, filterOpen, pagination, load, onRequest } = useListTable({
  pageKey: "rems-partner",
  fetcher: ({ page, limit, sortBy, descending }) => {
    // The counts ride along with every read of the list — a filter, a search, a refresh — so the buttons
    // never describe a list other than the one on screen.
    refreshQuickCounts();
    return remsApi.list({ ...listFilters(), sortBy, descending, page, limit })
      .then((r) => ({ data: r?.data, total: r?.meta?.totalRecords }));
  },
  onError: (err) => notify.error(getApiErrorMessage(err))
});

const {
  filters, filterableColumns, filterChips, removeFilter, clearFilters, rangeBounds
} = useColumnFilters(columns, rows, { server: true });

// How many messages and emails sit behind each row's icons: one read per page.
const { sync: syncCounts, conversationCount, emailCount, conversationTip, emailTip } = useRemsRowCounts();
watch(rows, (list) => syncCounts(list.map((r) => r.id)));
// Draft is preselected for a reader who has never changed or cleared these shortcuts.
useFilterMemory("rems-partner", {
  ownership, status: toRef(filters, "status"), emsFormState: toRef(filters, "emsFormState")
}, { status: REMS_STATUS.DRAFT });
// A dashboard card's link names the view it counted, so it wins over what was remembered.
if ("status" in route.query) {
  filters.status = route.query.status || null;
  filters.emsFormState = null;
  if (["mine", "all"].includes(route.query.ownership)) ownership.value = route.query.ownership;
}

// The column chips plus one per standalone filter, so everything narrowing the list is visible in the
// same place and removable the same way.
const extraChips = [{ key: "contact", label: "Contact" }];
const allChips = computed(() => [
  ...filterChips.value,
  ...extraChips.filter((c) => extras[c.key]).map((c) => ({ key: c.key, label: `${c.label}: ${extras[c.key]}` }))
]);
const onRemoveFilter = (key) => {
  if (key in extras) extras[key] = "";
  else removeFilter(key);
};
const onClearFilters = () => {
  clearFilters();
  extraChips.forEach((c) => { extras[c.key] = ""; });
};

const reload = debounce(() => { pagination.value.page = 1; load(); }, 300);
watch([search, filters, extras, ownership], reload, { deep: true });

// ---- The reader's own marks on these rows ----
// A pin floats a row to the top of the page and a colour tints.
const canMarkRows = computed(() => has(Permissions.RemsRequestsRead));

const {
  palette: markPalette, pinnedRowKeys, pinLimitReached, isPinned, togglePin,
  colours: rowColours, colourOf, applyColour, busyId: markBusyId, sync: syncMarks
} = useRowPersonalisation(EntityType.Rems);

// After every load, never per row: the colours come back for the whole page in one read, and the pins
// are the user's own small set, fetched once.
watch(rows, (list) => {
  if (canMarkRows.value) syncMarks(list.map((r) => r.id));
});

// Straight to the form.
const viewRoute = (row) => ({ name: "rems_request", params: { id: row.id } });
const editRoute = (row) => ({ name: "rems_request_edit", params: { id: row.id } });

// ---- Copy ----
// A new draft for the same client with the setup carried over; it opens on the setup tab, where the blank
// tax card is the first thing to fill.
const copying = ref(null);
const copyRequest = async (row) => {
  const ok = await confirm({
    title: "Copy this request",
    message: `A new draft for ${row.clientName} with ${row.remsNumber}'s engagement setup carried over — team, ` +
      "fees, marketing tags, commission and files. Its fiscal year end and due dates start blank. Continue?",
    confirmLabel: "Copy"
  });
  if (!ok) return;
  copying.value = row.id;
  try {
    const copy = await remsApi.copy(row.id);
    notify.success(`${copy.remsNumber} created from ${row.remsNumber}.`);
    router.push({ name: "rems_request_edit", params: { id: copy.id }, query: { tab: "setup" } });
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    copying.value = null;
  }
};

// ---- Delete ----
// A soft delete: the draft leaves the list and stays restorable from Show deleted.
const deleting = ref(null);
const deleteDraft = async (row) => {
  const ok = await confirm({
    title: "Delete this draft",
    message: `Delete draft ${row.remsNumber} for ${row.clientName}? It is removed from the list. ` +
      "If this is the client's only request, the client is removed as well.",
    confirmLabel: "Delete",
    type: "danger"
  });
  if (!ok) return;
  deleting.value = row.id;
  try {
    const res = await remsApi.remove(row.id);
    notify.success(res?.data?.clientDeleted
      ? `${row.remsNumber} deleted, and ${row.clientName} with it: this was their only request.`
      : `${row.remsNumber} deleted.`);
    load();
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    deleting.value = null;
  }
};

// ---- Create ----
// The same page as Edit, on its own path.
const openCreate = () => {
  router.push({ name: "rems_request_new" });
};

// ---- Conversation ----
const conversationOpen = ref(false);
const conversationId = ref(null);
const conversationSubtitle = ref("");
const openConversation = (row) => {
  conversationId.value = row.id;
  // The client, not a title: a request has no title of its own any more — it is identified by who it is for.
  conversationSubtitle.value = rowLabel(row);
  conversationOpen.value = true;
};

// ---- Email log ----
// The client's side of the correspondence: every intake-form email sent for this request and what the
// provider reported back, with Send Reminder on it for a client who has not answered yet.
const emailLogOpen = ref(false);
const emailLogId = ref(null);
const emailLogSubtitle = ref("");
const openEmailLog = (row) => {
  emailLogId.value = row.id;
  emailLogSubtitle.value = rowLabel(row);
  emailLogOpen.value = true;
};

// How a request names itself in a dialog title bar.
const rowLabel = (row) => [row.remsNumber, row.clientName].filter(Boolean).join(" — ");
</script>
