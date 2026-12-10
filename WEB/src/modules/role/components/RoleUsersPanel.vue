<template>
  <div class="role-users-panel">
    <!-- Everyone comes in one call, so the table pages, sorts and searches them here. -->
    <app-data-table
      page-key="role_users"
      row-key="userId"
      title="Users"
      :rows="filteredMembers"
      :columns="columns"
      :loading="loading"
      client-sort
      default-sort-by="displayName"
      :default-descending="false"
      @refresh="load"
    >
      <template #actions>
        <app-info-tip
          text="Everyone in this tenant holding the role. Somebody with no role here at all is not on the list: a role is how a person belongs to a tenant, so their first one is granted on the Users page."
        />
        <q-input
          v-model="search" dense outlined clearable debounce="200"
          placeholder="Search name, email or role" class="role-users-panel__search"
        >
          <template #prepend><q-icon name="o_search" /></template>
        </q-input>
        <q-btn unelevated no-caps color="primary" icon="o_person_add" label="Add" @click="openAdd" />
      </template>

      <template #body-cell-isActive="cell">
        <q-td :props="cell">
          <q-badge :color="cell.value ? 'positive' : 'grey'">{{ cell.value ? "Active" : "Inactive" }}</q-badge>
        </q-td>
      </template>

      <template #body-cell-actions="cell">
        <q-td :props="cell">
          <!-- Their last role here IS their access to the tenant; ending that is a decision taken on their
               own page, where it says so. -->
          <q-btn
            flat round dense color="negative" icon="o_remove_circle_outline"
            :disable="cell.row.isOnlyRole" @click="removeMember(cell.row)"
          >
            <q-tooltip>
              {{ cell.row.isOnlyRole ? "Their only role here — remove their access from the Users page" : "Remove" }}
            </q-tooltip>
          </q-btn>
        </q-td>
      </template>
    </app-data-table>

    <!-- Add Users dialog -->
    <q-dialog v-model="addOpen" persistent>
      <q-card style="min-width: 420px; max-width: 92vw;">
        <q-card-section class="text-h6">Add users to this role</q-card-section>
        <q-separator />
        <q-card-section>
          <app-select
            v-model="selectedToAdd" user-cards :options="candidateOptions" label="Users" multiple
            :loading="loadingCandidates"
            info="Everyone in this tenant who does not hold the role yet. Somebody with no role here at all gets their first one on the Users page."
          />
        </q-card-section>
        <q-separator />
        <q-card-actions align="right">
          <q-btn flat no-caps color="grey-8" label="Cancel" @click="addOpen = false" />
          <q-btn
            unelevated no-caps color="primary" label="Add" :loading="adding"
            :disable="!selectedToAdd.length" @click="confirmAdd"
          />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script setup>
import { ref, computed, watch } from "vue";
import { roleApi, getApiErrorMessage } from "services/api";
import { useNotify } from "composables/useNotify";
import { useConfirm } from "composables/useConfirm";
import AppDataTable from "components/common/AppDataTable.vue";
import AppSelect from "components/common/AppSelect.vue";
import AppInfoTip from "components/common/AppInfoTip.vue";

// Who holds this role in the active tenant.
const props = defineProps({
  roleId: { type: String, default: null },
  roleName: { type: String, default: "" }
});

const emit = defineEmits(["loaded"]);

const notify = useNotify();
const { confirm } = useConfirm();

const members = ref([]);
const loading = ref(false);

const load = async () => {
  if (!props.roleId) {
    members.value = [];
    return;
  }
  loading.value = true;
  try {
    members.value = (await roleApi.users(props.roleId)) || [];
    // The page above shows the count in its summary; it comes from here rather than being fetched twice.
    emit("loaded", members.value.length);
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    loading.value = false;
  }
};

watch(() => props.roleId, load, { immediate: true });

// What else they hold here is the context for deciding whether this role can go.
const otherRolesOf = (member) => (member.otherRoles?.length ? member.otherRoles.join(", ") : "");

const columns = [
  { name: "displayName", label: "Name", field: "displayName", align: "left", sortable: true, default: true, userId: (r) => r.userId },
  { name: "email", label: "Email", field: (r) => r.email || "", align: "left", sortable: true, default: true },
  { name: "otherRoles", label: "Other Roles", field: otherRolesOf, align: "left", sortable: true, default: true },
  { name: "isActive", label: "Status", field: "isActive", align: "left", sortable: true, default: true },
  { name: "actions", label: "Actions", field: "actions", align: "left" }
];

// ---- Quick search ----
const search = ref("");
const filteredMembers = computed(() => {
  const term = (search.value || "").trim().toLowerCase();
  if (!term) return members.value;
  return members.value.filter((m) =>
    [m.displayName, m.email, ...(m.otherRoles || [])].some((v) => (v || "").toLowerCase().includes(term)));
});

// ---- Add ----
const addOpen = ref(false);
const adding = ref(false);
const selectedToAdd = ref([]);
const candidates = ref([]);
const loadingCandidates = ref(false);

const candidateOptions = computed(() =>
  candidates.value.map((c) => ({ label: c.email ? `${c.displayName} (${c.email})` : c.displayName, value: c.userId })));

const openAdd = async () => {
  selectedToAdd.value = [];
  addOpen.value = true;
  loadingCandidates.value = true;
  try {
    candidates.value = (await roleApi.userCandidates(props.roleId)) || [];
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    loadingCandidates.value = false;
  }
};

const confirmAdd = async () => {
  adding.value = true;
  try {
    const resp = await roleApi.addUsers(props.roleId, [...selectedToAdd.value]);
    addOpen.value = false;
    // The server's own words: it knows how many were granted, and when there was nothing to do.
    notify.success(resp?.message || "Role granted.");
  } catch (err) {
    // A capacity limit can stop part of a batch, and the message says which part — so reload either way.
    notify.error(getApiErrorMessage(err));
  } finally {
    adding.value = false;
    load();
  }
};

// ---- Remove ----
const removeMember = async (member) => {
  const ok = await confirm({
    title: "Remove role",
    message: `Take "${props.roleName}" away from ${member.displayName}? They keep their other roles here.`,
    confirmLabel: "Remove",
    type: "danger"
  });
  if (!ok) return;
  try {
    await roleApi.removeUser(props.roleId, member.userId);
    notify.success("Role removed.");
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    load();
  }
};

defineExpose({ load, members, openAdd, confirmAdd, removeMember, selectedToAdd });
</script>

<style scoped>
/* Matches the definition card beside it, so the two read as one set of cards. */
.role-users-panel :deep(.app-data-table) {
  border-radius: 12px;
}
.role-users-panel__search {
  width: 240px;
  max-width: 100%;
}
</style>
