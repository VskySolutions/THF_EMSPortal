<template>
  <q-card flat bordered class="ae">
    <q-card-section class="ae__head row items-center">
      <div class="col">
        <div class="text-subtitle2 text-primary">
          <q-icon name="o_apartment" size="18px" class="q-mr-xs" />Other entities
        </div>
        <div class="text-caption text-grey-7">
          The client named these on their intake. Each one needs its own COP.
        </div>
      </div>
      <q-badge v-if="outstanding" color="orange-8">{{ outstanding }} outstanding</q-badge>
    </q-card-section>
    <q-separator />
    <q-list separator>
      <q-item v-for="row in rows" :key="row.id">
        <q-item-section>
          <!-- Truncated rather than allowed to set the row's width: the Create-COP button beside it is
               fixed, so a long business name would otherwise push it off a narrow card. -->
          <q-item-label class="ellipsis">
            {{ row.fullName }}
            <!-- A person off an individual's "Spouse & More Individuals": what they are to the client. -->
            <span v-if="row.isIndividual && row.relation" class="text-caption text-grey-7">({{ relationTypeLabel(row.relation) }})</span>
          </q-item-label>
          <q-item-label caption class="ellipsis">
            <app-email :email="row.emailAddress || ''" empty="no email" /> · {{ formatPhone(row.phoneNumber) || "no phone" }}
          </q-item-label>
        </q-item-section>
        <q-item-section side>
          <!-- Once an COP exists the row says so and links to it. -->
          <q-btn
            v-if="row.createdRemsId" flat dense no-caps size="sm" color="positive"
            icon="o_check_circle" :label="row.createdRemsNumber || 'COP created'"
            :to="{ name: 'rems_request', params: { id: row.createdRemsId } }"
          />
          <q-btn
            v-else-if="!readonly" unelevated dense no-caps size="sm" color="primary" icon="o_add"
            label="Create COP" @click="$emit('create-ems', row)"
          />
          <!-- Read-only: the gap is stated, not offered — Create COP is on the form. -->
          <span v-else class="text-caption text-orange-9">No COP yet</span>
        </q-item-section>
      </q-item>
    </q-list>
  </q-card>
</template>

<script setup>
import { formatPhone } from "utils/phoneNumber";
import AppEmail from "components/common/AppEmail.vue";
// The client's other businesses, or the other people on an individual's return, and whether each has been
// turned into its own request yet.
import { computed } from "vue";
import { relationTypeLabel } from "modules/rems/useRemsIntakeForm";

const props = defineProps({
  rows: { type: Array, default: () => [] },
  // On the read-only request page: a row without a request says so instead of offering to raise one.
  readonly: { type: Boolean, default: false }
});
defineEmits(["create-ems"]);

const outstanding = computed(() => props.rows.filter((r) => !r.createdRemsId).length);
</script>

<style scoped>
.ae { border-radius: 10px; }
.ae__head { padding-bottom: 10px; }
</style>
