<template>
  <dashboard-widget-wrapper
    :widget-key="widgetKey"
    :title="title"
    :loading="loading"
    :error="error"
    :collapsed="collapsed"
    action-label="View all"
    :action-route="{ name: 'uf_mentions' }"
    @retry="$emit('retry')"
    @update:collapsed="(v) => $emit('update:collapsed', v)"
  >
    <template #title-append>
      <q-badge v-if="data?.unread" color="primary" class="q-ml-sm" :label="`${data.unread} unread`" />
    </template>

    <div v-if="!data?.rows.length" class="text-grey-6 q-pa-md text-center">Nobody has mentioned you yet.</div>
    <q-list v-else separator>
      <q-item v-for="m in data.rows" :key="m.id" clickable class="mention-row" @click="open(m)">
        <q-item-section>
          <q-item-label class="row items-center no-wrap">
            <q-badge v-if="!m.isRead" rounded color="primary" class="q-mr-sm" />
            <span :class="m.isRead ? '' : 'text-weight-medium'">{{ m.authorName || "Unknown" }}</span>
          </q-item-label>
          <q-item-label caption lines="2">{{ stripHtml(m.preview) }}</q-item-label>
        </q-item-section>
        <q-item-section side top class="mention-row__date">{{ formatDateTime(m.createdOnUtc) }}</q-item-section>
      </q-item>
    </q-list>
  </dashboard-widget-wrapper>
</template>

<script setup>
import { useRouter } from "vue-router";
import DashboardWidgetWrapper from "components/dashboard/DashboardWidgetWrapper.vue";
import { ufNotificationApi } from "services/api";
import { useDateFormat } from "composables/useDateFormat";
import { useEntityMeta } from "composables/uf/useEntityMeta";
import { stripHtml } from "utils/richText";

defineProps({
  widgetKey: { type: String, default: "" },
  title: { type: String, default: "Mentions" },
  loading: { type: Boolean, default: false },
  error: { type: [String, null], default: null },
  collapsed: { type: Boolean, default: false },
  // { rows, unread }: the reader's own mentions, unread first, and how many are unread in all.
  data: { type: [Object, null], default: null }
});
defineEmits(["retry", "update:collapsed"]);

const router = useRouter();
const { formatDateTime } = useDateFormat();
const { routeFor } = useEntityMeta();

// As the Mention inbox opens one: read from now on, then the record it was written on.
const open = async (m) => {
  if (!m.isRead) {
    try { await ufNotificationApi.markMentionRead(m.id); } catch { /* opening it matters more than the flag */ }
  }
  router.push(routeFor(m.entityType, m.entityId));
};
</script>

<style scoped>
.mention-row { padding-left: 0; padding-right: 0; }
.mention-row__date { white-space: nowrap; font-size: 12px; }
</style>
