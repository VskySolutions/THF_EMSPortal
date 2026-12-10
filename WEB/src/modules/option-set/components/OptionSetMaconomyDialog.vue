<template>
  <q-dialog v-model="open" persistent :maximized="$q.screen.lt.md">
    <q-card class="osm-card">
      <q-card-section class="text-h6">Maconomy source</q-card-section>
      <q-separator />
      <q-card-section class="row q-col-gutter-md">
        <div class="col-12">
          <q-toggle v-model="form.isMaconomyOption" label="Fetch from Maconomy" />
          <div class="text-caption text-grey-7">
            While on, this list's values, labels and Maconomy numbers come from Maconomy, and a nightly sync
            keeps them in step. A value Maconomy no longer has is hidden here, never deleted.
          </div>
        </div>
        <!-- The source is only typed while the switch is on: off, the four boxes sit under a lock. -->
        <div class="col-12">
          <!-- A CSS grid, not a nested gutter row: that one's negative margin drags the lock up over the text above. -->
          <div class="osm-source">
            <div class="osm-fields">
              <app-text-field
                v-model="form.container" label="Container" :required="on" :disable="!on"
                :error="missing(form.container)" error-message="Enter the container."
                maxlength="100" hint="The Maconomy container to read, e.g. locations or specification2."
              />
              <app-text-field
                v-model="form.restriction" label="Restriction" :disable="!on"
                maxlength="500" hint="Optional filter, e.g. blocked = false."
              />
              <app-text-field
                v-model="form.valueField" label="Value field" :required="on" :disable="!on"
                :error="missing(form.valueField)" error-message="Enter the value field."
                maxlength="100" hint="Kept as each value's Maconomy number, e.g. locationname."
              />
              <app-text-field
                v-model="form.textField" label="Text field" :required="on" :disable="!on"
                :error="missing(form.textField)" error-message="Enter the text field."
                maxlength="100" hint="Becomes each value's label, e.g. description."
              />
            </div>
            <div v-if="!on" class="osm-lock" aria-hidden="true">
              <div class="osm-lock__note">
                <q-icon name="o_lock" size="22px" />
                <span>Switch Fetch from Maconomy on to set the source</span>
              </div>
            </div>
          </div>
        </div>

        <!-- What Test read. Nothing here is saved. -->
        <div v-if="result && on" class="col-12">
          <q-banner v-if="result.problem" dense rounded class="bg-validation q-mb-sm">
            <template #avatar><q-icon name="o_warning" /></template>
            {{ result.problem }}
          </q-banner>
          <div class="text-body2 q-mb-xs">
            <q-icon v-if="tested" name="o_check_circle" color="positive" size="18px" class="q-mr-xs" />{{ resultLine }}
          </div>
          <q-markup-table v-if="result.rows.length" flat bordered dense class="osm-rows">
            <thead>
              <tr>
                <th class="text-left">Value</th>
                <th class="text-left">Text</th>
                <th class="text-left">On a sync</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in result.rows" :key="row.value">
                <td>{{ row.value }}</td>
                <td>{{ row.text }}</td>
                <td>
                  <q-badge :color="statusOf(row).color" :label="statusOf(row).label" />
                  <span v-if="row.status === 'Renamed'" class="text-caption text-grey-7 q-ml-sm">was {{ row.currentLabel }}</span>
                </td>
              </tr>
            </tbody>
          </q-markup-table>
          <div v-if="result.toDeactivate.length" class="text-body2 text-validation q-mt-sm">
            Not in Maconomy, so a sync hides {{ result.toDeactivate.length === 1 ? "it" : "them" }}:
            {{ result.toDeactivate.join(", ") }}
          </div>
        </div>
      </q-card-section>
      <q-separator />
      <q-card-actions align="right" class="osm-actions">
        <q-btn v-close-popup flat no-caps color="grey-8" label="Cancel" />
        <!-- Spans, so the reason still shows while a button is disabled. -->
        <span>
          <q-btn outline no-caps color="primary" icon="o_science" label="Test" :loading="testing" :disable="!on" @click="test" />
          <q-tooltip>{{ on ? "Read the values from Maconomy without saving anything" : "Switch Fetch from Maconomy on first" }}</q-tooltip>
        </span>
        <span>
          <q-btn unelevated no-caps color="primary" label="Save" :loading="saving" :disable="!canSave" @click="save" />
          <q-tooltip v-if="!canSave">Switch Fetch from Maconomy on first</q-tooltip>
        </span>
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script setup>
// Where a list's values come from in Maconomy. Test reads the rows and says what a sync would do;
// Save stores the source and syncs nothing by itself.
import { ref, reactive, computed, watch } from "vue";
import { optionSetApi, getApiErrorMessage } from "services/api";
import { useNotify } from "composables/useNotify";
import AppTextField from "components/common/AppTextField.vue";

const props = defineProps({
  modelValue: { type: Boolean, default: false },
  setId: { type: String, required: true },
  // The list's saved source: { isMaconomyOption, container, valueField, textField, restriction }.
  source: { type: Object, default: null }
});
const emit = defineEmits(["update:modelValue", "saved"]);

const notify = useNotify();
const saving = ref(false);
const testing = ref(false);
const result = ref(null);

const form = reactive({ isMaconomyOption: false, container: "", valueField: "", textField: "", restriction: "" });

const open = computed({
  get: () => props.modelValue,
  set: (v) => emit("update:modelValue", v)
});

watch(
  () => props.modelValue,
  (isOpen) => {
    if (!isOpen) return;
    result.value = null;
    showMissing.value = false;
    Object.assign(form, {
      isMaconomyOption: !!props.source?.isMaconomyOption,
      container: props.source?.container || "",
      valueField: props.source?.valueField || "",
      textField: props.source?.textField || "",
      restriction: props.source?.restriction || ""
    });
  }
);

const complete = computed(() => !!(form.container.trim() && form.valueField.trim() && form.textField.trim()));

// Test passed for exactly what is in the boxes now. Any edit afterwards asks for a new Test.
const tested = computed(() => !!result.value && !result.value.problem);
watch(
  () => [form.container, form.valueField, form.textField, form.restriction],
  () => { result.value = null; }
);

const on = computed(() => form.isMaconomyOption);

// Test and Save are live whenever the switch is on; what is missing is said when one is pressed.
// Off, Save is live only to switch off a list that is fetched today.
const canSave = computed(() => on.value || !!props.source?.isMaconomyOption);

// The three mandatory boxes turn red once Test or Save has been pressed with one left empty.
const showMissing = ref(false);
const missing = (value) => on.value && showMissing.value && !value.trim();
watch(on, () => { showMissing.value = false; });
const ready = () => {
  showMissing.value = !complete.value;
  return complete.value;
};

const payload = () => ({
  isMaconomyOption: form.isMaconomyOption,
  container: form.container.trim() || null,
  valueField: form.valueField.trim() || null,
  textField: form.textField.trim() || null,
  restriction: form.restriction.trim() || null
});

const STATUS = {
  New: { label: "Added", color: "primary" },
  Renamed: { label: "Renamed", color: "orange-8" },
  Linked: { label: "Matched by name", color: "teal" },
  InStep: { label: "In step", color: "positive" },
  Hidden: { label: "Stays hidden here", color: "grey-6" }
};
const statusOf = (row) => STATUS[row.status] || { label: row.status, color: "grey-6" };

const resultLine = computed(() => {
  const rows = result.value?.rows || [];
  const count = (status) => rows.filter((r) => r.status === status).length;
  return `Maconomy returned ${rows.length} value${rows.length === 1 ? "" : "s"}: ` +
    `${count("New")} to add, ${count("Renamed")} to rename, ${result.value.toDeactivate.length} to hide.`;
});

const test = async () => {
  if (!ready()) return;
  testing.value = true;
  try {
    result.value = await optionSetApi.testMaconomy(props.setId, payload());
  } catch (err) {
    result.value = null;
    notify.error(getApiErrorMessage(err));
  } finally {
    testing.value = false;
  }
};

const save = async () => {
  // Switching on is saved only after a Test that returned values for what is in the boxes now.
  if (on.value) {
    if (!ready()) return;
    if (!tested.value) {
      notify.warning(result.value?.problem
        ? "Test did not return usable values, so the source cannot be saved."
        : "Press Test first. The source is saved once Maconomy returns values with it.");
      return;
    }
  }
  saving.value = true;
  try {
    const saved = await optionSetApi.saveMaconomy(props.setId, payload());
    notify.success("Maconomy source saved.");
    open.value = false;
    emit("saved", saved);
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    saving.value = false;
  }
};
</script>

<style scoped>
.osm-card { width: 720px; max-width: 96vw; }
.osm-rows { max-height: 320px; overflow: auto; }
.osm-actions { gap: 8px; }
.osm-source { position: relative; }
.osm-fields { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; }
@media (max-width: 599px) { .osm-fields { grid-template-columns: 1fr; } }
.osm-lock {
  position: absolute; inset: -8px; z-index: 1; border-radius: 8px;
  display: flex; align-items: center; justify-content: center;
  background: color-mix(in srgb, var(--teal-050) 72%, transparent); cursor: not-allowed;
}
.osm-lock__note {
  display: flex; align-items: center; gap: 8px; padding: 8px 14px; border-radius: 999px;
  background: #fff; border: 1px solid var(--line); color: var(--ink-700); font-size: 13px;
}
</style>
