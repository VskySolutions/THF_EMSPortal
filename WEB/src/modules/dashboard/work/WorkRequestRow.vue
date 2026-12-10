<template>
  <!-- One request on a dashboard card: its number, who it is for, and what the card says about it. -->
  <q-item clickable :to="to" class="work-row">
    <q-item-section>
      <q-item-label class="row items-center no-wrap">
        <span class="text-weight-medium q-mr-sm work-row__number">{{ number }}</span>
        <app-name-with-suffix class="ellipsis" :name="clientName" :suffix="clientNameSuffix" />
      </q-item-label>
    </q-item-section>
    <q-item-section side class="work-row__side">
      <slot />
    </q-item-section>
  </q-item>
</template>

<script setup>
import AppNameWithSuffix from "components/common/AppNameWithSuffix.vue";

defineProps({
  number: { type: String, default: "" },
  clientName: { type: String, default: "" },
  clientNameSuffix: { type: [String, null], default: "" },
  to: { type: [Object, String], required: true }
});
</script>

<style scoped>
.work-row { padding-left: 0; padding-right: 0; }
.work-row__number { white-space: nowrap; }
.work-row__side { white-space: nowrap; }
</style>
