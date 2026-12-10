<template>
  <app-form-drawer
    v-model="open"
    :title="item ? 'Edit Value' : 'New Value'"
    :save-label="item ? 'Save' : 'Add'"
    :saving="saving"
    @submit="submit"
  >
    <!-- One grid, two columns from tablet up, so the whole value fits without scrolling. -->
    <q-form ref="formRef" greedy class="row q-col-gutter-md">
      <!-- Two blocks: what the portal holds about the value, then what Maconomy knows it as. -->
      <div class="col-12 section-subhead oi-first">System</div>

      <app-text-field
        v-model="form.label"
        class="col-12 col-sm-6"
        label="Label *"
        :readonly="maconomyFed"
        :hint="maconomyFed ? 'From Maconomy. Rename it there.' : 'Shown to users, e.g. NET 30'"
        :rules="[(v) => !!(v || '').trim() || 'Label is required']"
      >
        <template v-if="maconomyFed" #append>
          <q-icon name="o_lock" size="18px" color="grey-6" />
        </template>
      </app-text-field>
      <!-- The stored code. -->
      <app-text-field
        v-model="form.value"
        class="col-12 col-sm-6"
        label="Value *"
        :readonly="isSystemItem"
        :hint="isSystemItem ? 'Fixed: the application writes this code.' : 'Stored code, e.g. net_30'"
        :rules="[(v) => !!(v || '').trim() || 'Value is required']"
        :error="!!valueError"
        :error-message="valueError"
        @update:model-value="valueError = ''"
      >
        <template v-if="isSystemItem" #append>
          <q-icon name="o_lock" size="18px" color="grey-6" />
        </template>
      </app-text-field>

      <!-- Surfaced as this value's tooltip wherever it is offered or displayed. -->
      <app-text-field
        v-model="form.description"
        class="col-12"
        label="Description"
        type="textarea"
        autogrow
        hint="Optional. Shown as this value's tooltip wherever it appears."
      />

      <!-- Dependent lists: the parent-list values this one is offered under. -->
      <app-select
        v-if="parentOptions.length"
        v-model="form.parentItemIds"
        class="col-12"
        :options="parentOptions"
        :label="parentName ? `Valid under (${parentName})` : 'Valid under'"
        multiple
        hint="Leave empty to offer this value under every one."
      />

      <!-- How the value is drawn wherever it is rendered. -->
      <app-text-field v-model="form.backgroundColor" class="col-12 col-sm-4" label="Background colour" placeholder="#e3f2fd" clearable>
        <template #append>
          <q-icon name="o_palette" class="cursor-pointer" :style="{ color: form.backgroundColor || '#9e9e9e' }">
            <q-popup-proxy cover transition-show="scale" transition-hide="scale">
              <q-color v-model="form.backgroundColor" format-model="hex" default-view="palette" />
            </q-popup-proxy>
          </q-icon>
        </template>
      </app-text-field>
      <app-text-field v-model="form.textColor" class="col-12 col-sm-4" label="Text colour" placeholder="#0d47a1" clearable>
        <template #append>
          <q-icon name="o_format_color_text" class="cursor-pointer" :style="{ color: form.textColor || '#9e9e9e' }">
            <q-popup-proxy cover transition-show="scale" transition-hide="scale">
              <q-color v-model="form.textColor" format-model="hex" default-view="palette" />
            </q-popup-proxy>
          </q-icon>
        </template>
      </app-text-field>
      <app-text-field v-model="form.icon" class="col-12 col-sm-4" label="Icon" placeholder="o_support_agent" clearable>
        <template #append>
          <q-icon :name="form.icon || 'o_help_outline'" :color="form.icon ? 'primary' : 'grey-5'">
            <q-tooltip>A Material icon name, e.g. o_support_agent</q-tooltip>
          </q-icon>
        </template>
      </app-text-field>

      <!-- The switches and the preview share a line. -->
      <div class="col-12 oi-line">
        <q-toggle v-model="form.isDefault" dense label="Default selection" />
        <!-- Hiding a value is refused only on a closed list, where it is a state the application still sets. -->
        <q-toggle v-if="item && !(isSystemItem && setIsClosed)" v-model="form.isActive" dense label="Active" />
        <q-space />
        <span class="text-caption text-grey-7">Preview</span>
        <q-chip
          dense
          class="q-ma-none"
          :style="{ backgroundColor: form.backgroundColor || '#e0e0e0', color: form.textColor || '#212121' }"
          :icon="form.icon || undefined"
          :label="form.label || 'Sample'"
        />
      </div>

      <div class="col-12 section-subhead">Maconomy</div>
      <!-- The number Maconomy files this value under, where a sync needs one. Blank means Maconomy gets no value for it. -->
      <app-text-field
        v-model="form.maconomyNumber"
        class="col-12 col-sm-6"
        label="Maconomy number"
        maxlength="64"
        :readonly="maconomyFed"
        :hint="maconomyFed ? 'From Maconomy: the value this list is matched on.' : 'Optional. Blank sends Maconomy no value.'"
      >
        <template #append>
          <q-icon v-if="maconomyFed" name="o_lock" size="18px" color="grey-6" />
          <q-icon v-else name="o_info" size="18px" color="grey-6">
            <q-tooltip max-width="320px">
              Entity type: the specification 6 number. Industry: the specification 1 number. Service line: the
              template job number. Job type: the specification 2 value, only where it differs from the label.
              Department: the location number.
            </q-tooltip>
          </q-icon>
        </template>
      </app-text-field>
    </q-form>
  </app-form-drawer>
</template>

<script setup>
import { ref, reactive, computed, watch } from "vue";
import { optionSetApi, getApiErrorMessage, getApiErrorCode, ApiErrorCodes } from "services/api";
import { useNotify } from "composables/useNotify";
import AppFormDrawer from "components/common/AppFormDrawer.vue";
import AppTextField from "components/common/AppTextField.vue";
import AppSelect from "components/common/AppSelect.vue";

const props = defineProps({
  modelValue: { type: Boolean, default: false },
  setId: { type: String, required: true },
  // Null = create a new value; otherwise the value being edited.
  item: { type: Object, default: null },
  // For dependency lists: the parent set's items as { label, value } options.
  parentOptions: { type: Array, default: () => [] },
  parentName: { type: String, default: "" },
  // Whether the LIST is closed — the application branches on its values and the set of them is fixed.
  // Decides only whether a seeded value may be hidden; the code lock is per-item (see isSystemItem).
  setIsClosed: { type: Boolean, default: false },
  // The list is fed from Maconomy: the label and the Maconomy number are Maconomy's, shown and not typed.
  maconomyFed: { type: Boolean, default: false }
});
const emit = defineEmits(["update:modelValue", "saved"]);

const notify = useNotify();
const formRef = ref(null);
const saving = ref(false);
const valueError = ref("");

// A value the application itself writes and branches on — an approval status, a form state.
const isSystemItem = computed(() => !!props.item?.isSystem);

const blankForm = () => ({
  label: "",
  value: "",
  description: "",
  maconomyNumber: "",
  parentItemIds: [],
  isDefault: false,
  isActive: true,
  backgroundColor: null,
  textColor: null,
  icon: null
});
const form = reactive(blankForm());

const open = computed({
  get: () => props.modelValue,
  set: (v) => emit("update:modelValue", v)
});

// Hydrate whenever the drawer opens, for the value given or for a new one.
watch(
  () => props.modelValue,
  (isOpen) => {
    if (!isOpen) return;
    valueError.value = "";
    formRef.value?.resetValidation();
    if (props.item) {
      Object.assign(form, blankForm(), {
        label: props.item.label,
        value: props.item.value,
        description: props.item.description || "",
        maconomyNumber: props.item.maconomyNumber || "",
        parentItemIds: [...(props.item.parentItemIds || [])],
        isDefault: props.item.isDefault,
        isActive: props.item.isActive,
        backgroundColor: props.item.backgroundColor,
        textColor: props.item.textColor,
        icon: props.item.icon
      });
    } else {
      Object.assign(form, blankForm());
    }
  }
);

const submit = async () => {
  if (!(await formRef.value?.validate())) return;
  saving.value = true;
  try {
    const payload = {
      label: form.label.trim(),
      value: form.value.trim(),
      description: form.description.trim() || null,
      maconomyNumber: form.maconomyNumber.trim() || null,
      parentItemIds: form.parentItemIds || [],
      isDefault: form.isDefault,
      backgroundColor: form.backgroundColor || null,
      textColor: form.textColor || null,
      icon: form.icon?.trim() || null,
      // Not edited here, and the update replaces the whole value: sent back so it is not wiped.
      metadataJson: props.item?.metadataJson ?? null
    };
    if (props.item) {
      await optionSetApi.updateItem(props.setId, props.item.id, { ...payload, isActive: form.isActive });
      notify.success("Value updated.");
    } else {
      await optionSetApi.createItem(props.setId, payload);
      notify.success("Value added.");
    }
    open.value = false;
    emit("saved");
  } catch (err) {
    if (getApiErrorCode(err) === ApiErrorCodes.DuplicateIdentifier) {
      valueError.value = "This value already exists in the list.";
    } else {
      notify.error(getApiErrorMessage(err));
    }
  } finally {
    saving.value = false;
  }
};
</script>

<style scoped>
.oi-first { margin-top: 0; }
.oi-line { display: flex; align-items: center; flex-wrap: wrap; gap: 8px 24px; }
</style>
