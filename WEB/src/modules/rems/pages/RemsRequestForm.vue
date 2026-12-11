<template>
  <q-page padding>
    <app-detail-header :items="breadcrumbs" :back-to="backTo">
      <!-- Where the request stands, at the end of its name: its status, where its client and its job stand
           in Maconomy, and what the page is doing with what has been typed. -->
      <template #status>
        <!-- The row helper rather than the bare code, so a request nobody has picked up says so here
             exactly as it does in COP Review instead of reading as though an admin is already on it. -->
        <app-option-badge v-if="request" :option="requestStatusOption(request)" />
        <!-- Whether the approved client has reached Maconomy: a separate fact from the status beside it. -->
        <maconomy-sync-chip v-if="request?.maconomySync" :sync="request.maconomySync" />
        <!-- And whether the approved engagement has become a Maconomy job. -->
        <maconomy-sync-chip v-if="request?.maconomyJobSync" kind="job" :sync="request.maconomyJobSync" />
        <!-- Made with Copy: the request it came from, one click away. -->
        <q-chip
          v-if="request?.copiedFrom" clickable dense square outline color="primary" icon="o_file_copy"
          :label="`Copied from ${request.copiedFrom.remsNumber}`" @click="openCopiedFrom"
        >
          <q-tooltip>Open {{ request.copiedFrom.remsNumber }}, the request this one was copied from</q-tooltip>
        </q-chip>
        <div v-if="autoSaveOn" class="rf-save" :class="`rf-save--${saveChip.tone}`">
          <q-spinner v-if="saveState === 'saving'" size="14px" />
          <q-icon v-else :name="saveChip.icon" size="15px" />
          <q-tooltip>{{ saveMessage ? `${saveChip.text} — ${saveMessage}` : saveChip.text }}</q-tooltip>
        </div>
      </template>

      <template #actions>
        <!-- EVERY action on the request lives here, and every one is the same kind of button — a labelled
             rectangle with its icon: outlined for the reads and the secondary moves, filled for the one move
             the stage is about. Back, beside them, is that shape on every page. -->
        <div class="rf-head">
          <!-- The read-only page offers Conversation, Copy and Back and nothing else: every move on the request
               is made from the form, which the lists open as Edit or Manage. -->
          <q-btn
            v-if="request" outline no-caps color="primary" icon="o_forum" label="Conversation"
            @click="conversationOpen = true"
          />
          <template v-if="isEditing">
            <!-- The reads: the whole request on one page; what the client has been sent and whether it
                 landed; what has HAPPENED to the request, as against what it says; and the client's own form
                 link, for chasing them by any means other than the portal. -->
            <q-btn v-if="request" outline no-caps color="primary" icon="o_visibility" label="View" :to="viewRoute">
              <q-tooltip>The whole request on one page, read-only</q-tooltip>
            </q-btn>
            <q-btn
              v-if="canReadEmailLog" outline no-caps color="primary" icon="o_mark_email_read" label="Email log"
              @click="emailLogOpen = true"
            >
              <q-tooltip>What the client has been sent, and whether it landed</q-tooltip>
            </q-btn>
            <q-btn
              v-if="request" outline no-caps color="primary" icon="o_history" label="Activity"
              @click="activityOpen = true"
            >
              <q-tooltip>Activity log and tags</q-tooltip>
            </q-btn>
            <q-btn
              v-if="clientFormLink" outline no-caps color="primary" icon="o_content_copy" label="Client link"
              @click="copyClientFormLink"
            >
              <q-tooltip>Copy the client's intake form link</q-tooltip>
            </q-btn>
          </template>
          <!-- A new request from this one's setup: a client's next return starts here, not from blank. On the
               read-only page too — it changes nothing on the request being read. -->
          <q-btn
            v-if="canCopy" outline no-caps color="primary" icon="o_file_copy" label="Copy"
            :loading="copying" @click="copyRequest"
          >
            <q-tooltip max-width="320px">
              A new draft for the same client with this engagement setup carried over; its tax card starts blank
            </q-tooltip>
          </q-btn>
          <template v-if="isEditing">
            <!-- The moves. Each one hands the request on, and no stage offers more than two of them. -->
            <!-- Claiming the request. -->
            <q-btn
              v-if="canPickUp" unelevated no-caps color="amber-8" icon="o_pan_tool_alt"
              label="Pick up" :loading="acting" @click="pickUp"
            >
              <q-tooltip>Take this request on — its engagement setup becomes yours to work</q-tooltip>
            </q-btn>

            <!-- The workflow moves: each one hands the request to somebody else. -->
            <!-- Submitting to the client belongs at the end of the tabs, where the work it completes is; it
               is up here only on a request with no tabs past the first. -->
            <q-btn
              v-if="canSendToClient && !hasFinishTab" unelevated no-caps color="teal-7" icon="o_send"
              label="Submit to Client" :disable="!readyToSend" @click="openSend"
            >
              <q-tooltip v-if="!readyToSend">{{ sendBlockedReason }}</q-tooltip>
            </q-btn>
            <!-- The hand-off for a client whose intake is already on file, or on its way in on another request:
               nothing goes to them. Up here on the same terms as Submit to Client. -->
            <q-btn
              v-if="canSubmitForReview && !hasFinishTab" unelevated no-caps color="teal-7" icon="o_send"
              label="Submit for review" :disable="!readyToSubmitForReview" :loading="acting" @click="submitForReview"
            >
              <q-tooltip v-if="!readyToSubmitForReview" max-width="320px">{{ submitForReviewBlockedReason }}</q-tooltip>
            </q-btn>
            <q-btn
              v-if="canRemind" unelevated no-caps color="amber-8" icon="o_notifications_active"
              label="Send reminder" @click="openReminder"
            />
            <!-- The reply to Send back, and the only one of these buttons the INITIATOR or the CSE presses:
               it appears on a request that came back to them for rework. -->
            <q-btn
              v-if="canReturnToAdmin" unelevated no-caps color="primary" icon="o_assignment_turned_in"
              label="Return to reviewer" :loading="acting" @click="returnToAdmin"
            >
              <q-tooltip max-width="300px">
                Done with the changes — hand the request back to its reviewer, who is told it is waiting
              </q-tooltip>
            </q-btn>
            <!-- Send back and Hand back are two different moves that sound like one, and they sit two buttons
               apart. -->
            <q-btn
              v-if="canSendBack" outline no-caps color="orange-9" icon="o_assignment_return"
              label="Send back" @click="sendBackOpen = true"
            >
              <q-tooltip max-width="300px">
                Ask the partner or the CSE to change something — the request stays yours and comes back to
                you once they have
              </q-tooltip>
            </q-btn>
            <!-- Giving the request back to the queue. -->
            <q-btn
              v-if="canHandBack" outline no-caps color="grey-8" icon="o_undo"
              label="Hand back" :loading="acting" @click="handBack"
            >
              <q-tooltip max-width="300px">
                Give this request up — it goes back to COP Review for somebody else to pick up, and stops
                being yours
              </q-tooltip>
            </q-btn>
            <!-- A Tenant Admin's way to free a request whose reviewer is away. -->
            <q-btn
              v-if="canRelease" outline no-caps color="grey-8" icon="o_lock_open"
              label="Release" :loading="acting" @click="release"
            >
              <q-tooltip max-width="300px">
                Take this request from {{ request?.assignedAdmin?.name || "its reviewer" }} and put it back in
                COP Review for somebody else to pick up
              </q-tooltip>
            </q-btn>
          </template>
        </div>
      </template>
    </app-detail-header>

    <acting-as-banner />

    <div v-if="loading" class="row flex-center q-pa-xl"><q-spinner color="primary" size="36px" /></div>

    <q-banner v-else-if="errorMsg" class="bg-red-1 text-red-9 rounded-borders">
      <template #avatar><q-icon name="o_error" color="red-9" /></template>
      {{ errorMsg }}
    </q-banner>

    <template v-else>
      <!-- Why this request is back with its initiator, and who said so. -->
      <q-banner v-if="openSendBack" dense class="rf-alert rf-alert--warn q-mb-md">
        <template #avatar><q-icon name="o_assignment_return" color="orange-9" /></template>
        <!-- Who it went to, on the returns that recorded a choice — the reader may be the CSE looking at
             a request the admin handed to the partner, or the other way round. -->
        <div class="text-weight-medium">
          Sent back by {{ openSendBack.returnedBy || "the reviewer" }}
          <template v-if="openSendBack.returnedTo"> — for {{ openSendBack.returnedTo }} to action</template>
        </div>
        <div>{{ openSendBack.reason }}</div>
      </q-banner>

      <q-banner v-if="declinedReasons.length" dense class="rf-alert rf-alert--reject q-mb-md">
        <template #avatar><q-icon name="o_gavel" color="red-9" /></template>
        <div class="text-weight-medium">The approvers declined this request</div>
        <ul class="q-my-xs q-pl-md">
          <li v-for="(r, i) in declinedReasons" :key="i">{{ r }}</li>
        </ul>
      </q-banner>

      <!-- Only a brand-new client fills the intake form; an existing Maconomy customer is not asked. -->
      <q-banner v-if="intakeNotNeeded" dense class="rf-alert rf-alert--lock q-mb-md">
        <template #avatar><q-icon name="o_info" color="blue-9" /></template>
        Existing Maconomy customer: no intake form is sent for this request.
      </q-banner>

      <!-- Why the form is read-only: on the form alone, which is where it could be otherwise. -->
      <q-banner v-if="isEditing && lockedReason" dense class="rf-alert rf-alert--lock q-mb-md">
        <template #avatar><q-icon name="o_lock" color="blue-9" /></template>
        {{ lockedReason }}
      </q-banner>

      <!-- ─── The workspace: the client's answers beside the referral being built from them ────────── -->
      <!-- Once the client has submitted, this page is two things read against each other — what they told
           us, and what the firm is filling in on the strength of it. -->
      <div ref="workRef" class="rf-work" :class="{ 'rf-work--split': showSubmittedPane }">
        <template v-if="showSubmittedPane">
          <div class="rf-work__pane" :style="{ flexBasis: `${splitPct}%` }">
            <q-card flat bordered class="rf-card rf-submitted">
              <div class="rf-submitted__head">
                <q-icon name="o_description" size="18px" color="primary" class="q-mr-xs" />
                <div class="col">
                  <div class="text-subtitle2 text-weight-medium">{{ paneTitle }}</div>
                  <div class="text-caption text-grey-7">{{ submittedNote }}</div>
                </div>
                <!-- Writing the client's answers, in the corner of the pane that holds them: correcting a
                     completed intake, or completing a form that is out with the client. -->
                <q-btn
                  v-if="isEditing && canEditSubmission" flat dense no-caps size="sm" color="primary" icon="o_edit"
                  :label="completingIntake ? 'Complete Form' : 'Edit Form'" @click="editFormOpen = true"
                >
                  <q-tooltip max-width="280px">{{ editFormHint }}</q-tooltip>
                </q-btn>
              </div>
              <q-separator />
              <div class="rf-submitted__body">
                <submitted-form-panel ref="submittedPanelRef" :rems-id="remsId" />
              </div>
            </q-card>
          </div>

          <!-- Draggable, and reachable from the keyboard: the arrow keys move it in steps, Home puts it
               back to the 40 / 60 it starts at. -->
          <div
            class="rf-work__gutter" role="separator" tabindex="0"
            aria-label="Resize the submitted form pane"
            aria-orientation="vertical"
            :aria-valuenow="Math.round(splitPct)" :aria-valuemin="MIN_SPLIT" :aria-valuemax="MAX_SPLIT"
            @pointerdown="startDrag" @dblclick="setSplit(DEFAULT_SPLIT)" @keydown="onGutterKey"
          >
            <span class="rf-work__grip" />
          </div>
        </template>

        <div class="rf-work__pane rf-work__pane--main">
          <!-- ═══ The read-only page: every part of the request on one page, in sections ═══ -->
          <template v-if="!isEditing">
            <!-- ---------- Client Information ---------- -->
            <q-card flat bordered class="rf-card rf-section">
              <div class="rf-section__head">
                <q-icon name="o_person" size="20px" color="primary" />
                <div class="rf-section__title">Client Information</div>
              </div>
              <q-separator />
              <div class="rf-section__body">
                <detail-grid :rows="clientRows" />
                <!-- Posting the client to Maconomy. Standalone from the approval above it, so it has its own
                     line and its own reason when it failed. Read-only here: Sync now lives on the Approvals
                     list and the Maconomy settings page. Shown only on a request whose client is posted at all. -->
                <div v-if="request?.maconomySync" class="rf-maconomy-sync q-mt-md">
                  <maconomy-sync-chip :sync="request.maconomySync" />
                  <span class="text-body2 text-grey-8">{{ maconomySyncNote }}</span>
                </div>
                <!-- The engagement as a Maconomy job. Read-only here too: Sync job now lives in the lists'
                     Actions column and on the Maconomy settings page's Job tab. Shown once the request is
                     approved. -->
                <div v-if="request?.maconomyJobSync" class="rf-maconomy-sync q-mt-sm">
                  <maconomy-sync-chip kind="job" :sync="request.maconomyJobSync" />
                  <span class="text-body2 text-grey-8">{{ maconomyJobSyncNote }}</span>
                </div>
                <!-- The client's other businesses, and whether each has been turned into its own request
                     yet. -->
                <additional-entities-panel
                  v-if="additionalEntities.length" :rows="additionalEntities" readonly class="q-mt-md"
                />
              </div>
            </q-card>

            <!-- ---------- Engagement Setup ---------- -->
            <q-card flat bordered class="rf-card rf-section">
              <div class="rf-section__head">
                <q-icon name="o_work" size="20px" color="primary" />
                <div class="rf-section__title">Engagement Setup</div>
              </div>
              <q-separator />
              <div class="rf-section__body">
                <div v-if="!setupEngagement" class="text-grey-7">{{ noEngagementNote }}</div>
                <detail-grid v-else :rows="setupRows" />
              </div>
            </q-card>

            <!-- ---------- Marketing ---------- -->
            <q-card v-if="setupEngagement" flat bordered class="rf-card rf-section">
              <div class="rf-section__head">
                <q-icon name="o_campaign" size="20px" color="primary" />
                <div class="rf-section__title">Marketing</div>
              </div>
              <q-separator />
              <div class="rf-section__body">
                <detail-grid :rows="marketingRows" />
              </div>
            </q-card>

            <!-- ---------- Commission ---------- -->
            <q-card v-if="setupEngagement" flat bordered class="rf-card rf-section">
              <div class="rf-section__head">
                <q-icon name="o_payments" size="20px" color="primary" />
                <div class="rf-section__title">Commission</div>
              </div>
              <q-separator />
              <div class="rf-section__body">
                <detail-grid :rows="commissionRows" />
              </div>
            </q-card>

            <!-- ---------- Approval ---------- -->
            <!-- Who the engagement routes to, as the admins see it, and every round that has been sent with
                 every signature on it. Everybody gets the rounds once the client's intake is in; the approver
                 list itself is readable by the admins alone. -->
            <q-card v-if="showApprovalOnView" flat bordered class="rf-card rf-section">
              <div class="rf-section__head">
                <q-icon name="o_approval" size="20px" color="primary" />
                <div class="rf-section__title">Approval</div>
              </div>
              <q-separator />
              <div class="rf-section__body">
                <engagement-approval v-if="canManageApproval" :engagement="engagement" readonly />
                <q-banner v-else dense class="rf-alert rf-alert--lock">
                  <template #avatar><q-icon name="o_gavel" color="blue-9" /></template>
                  {{ approvalNote }}
                </q-banner>
                <approval-history :engagement-id="engagement.id" mode="rounds" class="q-mt-md" />
              </div>
            </q-card>
          </template>

          <!-- ═══ The form: a request is created and edited one tab at a time ═══ -->
          <q-card v-else flat bordered class="rf-card">
            <div class="rf-tabbar">
              <q-tabs
                v-model="tab" dense align="left" active-color="primary" indicator-color="primary"
                class="text-grey-7 rf-tabs col" no-caps inline-label
              >
                <q-tab
                  v-for="t in tabs" :key="t.name" :name="t.name" :icon="t.icon" :label="t.label" :disable="t.disable"
                />
              </q-tabs>

              <div class="rf-tabs__end">
                <!-- The one thing the tab strip cannot say for itself — why the rest of it is greyed out
                     — parked at the end of the strip it is about, and only while it is still true. -->
                <q-icon v-if="tabsNote" name="o_info" size="20px" color="primary" class="rf-tabs__note">
                  <q-tooltip anchor="bottom right" self="top right" max-width="320px" :delay="200">
                    {{ tabsNote }}
                  </q-tooltip>
                </q-icon>

                <!-- Step back. -->
                <q-btn
                  v-if="prevTab" flat dense no-caps color="primary" icon="o_chevron_left" label="Prev"
                  class="q-px-sm" @click="goTab(prevTab.name)"
                >
                  <q-tooltip>{{ prevTab.label }}</q-tooltip>
                </q-btn>

                <!-- The ONE save on the page: a request must exist before anything can be auto-saved
                     against it, so on a brand-new request the create IS the step forward. -->
                <q-btn
                  v-if="isNew" unelevated no-caps dense color="primary" icon-right="o_arrow_right"
                  label="Save and Continue" class="q-px-md" :loading="saving" @click="createDraft"
                />

                <!-- Filled while stepping on is the thing to do here, outlined where it shares the corner
                     with the two ways out — on that tab they are the point and this is the aside. -->
                <q-btn
                  v-else-if="showNext" dense no-caps color="primary" icon-right="o_chevron_right"
                  label="Next" class="q-px-md" :outline="atFinishTab" :unelevated="!atFinishTab"
                  @click="goTab(nextTab.name)"
                >
                  <q-tooltip>{{ nextTab.label }}</q-tooltip>
                </q-btn>

                <!-- Commission is where the initiator's own work ends: past it the tabs are the client's
                     answers and the approvers' round, neither of which they fill in. -->
                <q-btn
                  v-if="atFinishTab && canSendToClient" unelevated dense no-caps color="teal-7" icon="o_send"
                  label="Submit to Client" class="q-px-md" :disable="!readyToSend" @click="openSend"
                >
                  <q-tooltip v-if="!readyToSend">{{ sendBlockedReason }}</q-tooltip>
                </q-btn>
                <!-- A returning client is not asked again: the request goes straight to the admins. -->
                <q-btn
                  v-if="atFinishTab && canSubmitForReview" unelevated dense no-caps color="teal-7" icon="o_send"
                  label="Submit for review" class="q-px-md" :disable="!readyToSubmitForReview" :loading="acting"
                  @click="submitForReview"
                >
                  <q-tooltip v-if="!readyToSubmitForReview" max-width="320px">{{ submitForReviewBlockedReason }}</q-tooltip>
                </q-btn>
              </div>
            </div>
            <q-separator />

            <q-tab-panels v-model="tab" keep-alive animated>
              <!-- ---------- Client Information ---------- -->
              <q-tab-panel name="client">
                <!-- Entity Type, Industry and the CSE are the page's to save. All three are kept on the client. -->
                <client-information-fields
                  ref="clientFieldsRef"
                  v-model="clientForm"
                  v-model:entity-type="setupForm.entityType"
                  v-model:industry="setupForm.industry"
                  v-model:cse-user-id="setupForm.cseUserId"
                  :cse-options="cseChoices"
                  :cse-hint="cseHint"
                  :readonly="!canEditClient"
                  :client-locked="clientLocked"
                  :can-add-new="canAddNewClient"
                  :saved="request"
                  :compact="showSubmittedPane"
                  :setup-readonly="!canEditSetup"
                  :entity-type-options="entityTypeOptions"
                  :entity-type-locked="entityTypeLocked"
                  :industry-options="industryOptions"
                  :type-options="typeOptions"
                  :files="request?.files || []"
                  :attempted="attempted"
                  @change="markDirty('client')"
                  @remove-file="removeAttachment"
                />

                <additional-entities-panel
                  v-if="additionalEntities.length" :rows="additionalEntities" class="q-mt-md"
                  @create-ems="createFollowUp"
                />
              </q-tab-panel>

              <!-- ---------- Engagement Setup ---------- -->
              <q-tab-panel name="setup">
                <div v-if="!setupEngagement" class="text-grey-7">{{ noEngagementNote }}</div>

                <!-- The entity type goes down read-only: the Government Audit card keys off it. -->
                <engagement-setup-form
                  v-else
                  ref="setupRef"
                  :engagement="setupEngagement"
                  :entity-type="setupForm.entityType"
                  :dept-options="departmentOptions"
                  :service-line-options="serviceLineOptions"
                  :job-type-options="jobTypeOptions"
                  :department-directors="workspace?.departmentDirectors || []"
                  :executive-options="executiveChoices"
                  :billing-manager-options="billingManagerChoices"
                  :billing-period-options="billingPeriodOptions"
                  :personnel-level-options="personnelLevelOptions"
                  :editable="canEditSetup"
                  @change="markDirty('setup')"
                />
              </q-tab-panel>

              <!-- ---------- Marketing ---------- -->
              <q-tab-panel v-if="setupEngagement" name="marketing">
                <engagement-marketing
                  ref="marketingRef"
                  :engagement="setupEngagement" :marketing-groups="marketingGroups"
                  :marketing-unavailable="marketingUnavailable" :editable="canEditSetup"
                  @change="markDirty('marketing')"
                />
              </q-tab-panel>

              <!-- ---------- Commission ---------- -->
              <q-tab-panel v-if="setupEngagement" name="commission">
                <engagement-commission
                  ref="commissionRef"
                  :engagement="setupEngagement" :recipient-options="cseOptions" :editable="canEditSetup"
                  :reserved-recipients="reservedCommissionRecipients"
                  @change="markDirty('commission')"
                />
              </q-tab-panel>

              <!-- ---------- Approval ---------- -->
              <q-tab-panel v-if="showApprovalSection" name="approval">
                <template v-if="engagement">
                  <engagement-approval
                    v-if="canManageApproval"
                    :engagement="engagement" :can-send="canRouteForApproval"
                    :marketing-saved="marketingComplete" @status-changed="load"
                  />
                  <q-banner v-else dense class="rf-alert rf-alert--lock">
                    <template #avatar><q-icon name="o_gavel" color="blue-9" /></template>
                    {{ approvalNote }}
                  </q-banner>
                  <approval-history :engagement-id="engagement.id" class="q-mt-md" />
                </template>
              </q-tab-panel>
            </q-tab-panels>
          </q-card>
        </div>
      </div>

      <!-- No action bar: every button lives in one of the two corners at the top — the workflow moves in
           the header. -->
      <app-record-audit :audit="request?.audit" class="q-mt-md" />
    </template>

    <!-- All of them act on a saved request, so none of them exist while one is being composed. -->
    <template v-if="remsId">
      <send-back-dialog
        v-model="sendBackOpen" :rems-number="request?.remsNumber"
        :initiator-name="request?.audit?.createdBy || ''" :cse-name="request?.cse?.name || ''"
        :cse-eligible="!!request?.canSendBackToCse"
        @confirm="sendBack"
      />
      <send-ems-dialog v-model="sendOpen" :rems-id="remsId" :subtitle="subtitle" @sent="load" />
      <send-ems-dialog
        v-model="reminderOpen" mode="reminder" :rems-id="remsId" :subtitle="subtitle" @sent="load"
      />
      <conversation-dialog v-model="conversationOpen" :request-id="remsId" :subtitle="subtitle" />
      <email-log-dialog v-model="emailLogOpen" :rems-id="remsId" :subtitle="subtitle" @sent="load" />
      <activity-dialog v-model="activityOpen" :rems-id="remsId" :subtitle="subtitle" />
      <edit-submitted-form-dialog
        v-if="isEditing && canEditSubmission" v-model="editFormOpen" :rems-id="remsId" :subtitle="subtitle"
        :mode="completingIntake ? 'complete' : 'correct'"
        @saved="onSubmissionSaved"
      />
    </template>
  </q-page>
</template>

<script setup>
import { formatPhone } from "utils/phoneNumber";
// THE REMS form: one component behind two pages — the read-only request, in sections, and the tabbed
// form it is created and edited on. The read-only page is everybody's and offers Conversation, Copy and
// Back alone; every move on the request is made from the form, which the lists open as Edit or Manage.
import { ref, reactive, computed, watch, nextTick, onMounted, onBeforeUnmount } from "vue";
import { useRoute, useRouter, onBeforeRouteLeave } from "vue-router";
import { remsApi, getApiErrorMessage, webUrl } from "services/api";
import { isRefusalMessage } from "services/apiRefusals";
import { SHOW_MIDDLE_NAME, SHOW_BILL_RATES } from "modules/rems/remsFeatureFlags";
import { useNotify } from "composables/useNotify";
import { usePhoneFields } from "composables/usePhoneFields";
import { formatDateOnly, useDateFormat } from "composables/useDateFormat";
import { useConfirm } from "composables/useConfirm";
import { usePermissions, Permissions } from "composables/usePermissions";
import {
  useRemsMeta, useRemsOptionSets, useRemsEngagementOptionSets, useRemsEntityTypes, REMS_SEAT_ROLES,
  isCasDepartment, isAssuranceDepartment, isGcsDepartment, isTaxDepartment, requiresClientAcceptanceForm,
  isIndividualEntityType
} from "modules/rems/useRemsMeta";
import { useAutoSave } from "modules/rems/useAutoSave";
import { REMS_STATUS, REMS_REWORK_STATUSES, remsListOf } from "modules/rems/remsStatus";
import { useAuthStore } from "stores/auth";

import AppDetailHeader from "components/common/AppDetailHeader.vue";
import AppOptionBadge from "components/common/AppOptionBadge.vue";
import AppRecordAudit from "components/common/AppRecordAudit.vue";
import ActingAsBanner from "modules/rems/components/ActingAsBanner.vue";
import DetailGrid from "modules/rems/components/DetailGrid.vue";
import MaconomySyncChip from "modules/rems/components/MaconomySyncChip.vue";
import ClientInformationFields from "modules/rems/components/ClientInformationFields.vue";
import AdditionalEntitiesPanel from "modules/rems/components/AdditionalEntitiesPanel.vue";
import ApprovalHistory from "modules/rems/components/ApprovalHistory.vue";
import SendBackDialog from "modules/rems/components/SendBackDialog.vue";
import EngagementSetupForm from "modules/rems/components/engagement/EngagementSetupForm.vue";
import EngagementMarketing from "modules/rems/components/engagement/EngagementMarketing.vue";
import EngagementCommission from "modules/rems/components/engagement/EngagementCommission.vue";
import EngagementApproval from "modules/rems/components/engagement/EngagementApproval.vue";
import SendEmsDialog from "modules/rems/components/SendEmsDialog.vue";
import SubmittedFormPanel from "modules/rems/components/SubmittedFormPanel.vue";
import EditSubmittedFormDialog from "modules/rems/components/EditSubmittedFormDialog.vue";
import ConversationDialog from "modules/rems/components/ConversationDialog.vue";
import EmailLogDialog from "modules/rems/components/EmailLogDialog.vue";
import ActivityDialog from "modules/rems/components/ActivityDialog.vue";

const route = useRoute();
const router = useRouter();
const notify = useNotify();
const { phonesValid } = usePhoneFields();
const { confirm } = useConfirm();
const { has } = usePermissions();
const auth = useAuthStore();
const { emsFormActivity, requestStatusOption, approverRoleLabel, seesAllRequests } = useRemsMeta();
const { typeOptions, load: loadTypes } = useRemsOptionSets();
const { entityTypeOptions, load: loadEntityTypes } = useRemsEntityTypes();
const {
  departmentOptions, serviceLineOptions, jobTypeOptions, industryOptions,
  marketingGroups, marketingUnavailable,
  billingPeriodOptions, personnelLevelOptions,
  load: loadEngagementOptions
} = useRemsEngagementOptionSets();

// The three routes this page answers on. Which one is live is the whole of "what am I doing here": there
// is no id sentinel and no mode flag to keep in step with it.
const ROUTE_NEW = "rems_request_new";
const ROUTE_EDIT = "rems_request_edit";
const ROUTE_VIEW = "rems_request";

const isNew = computed(() => route.name === ROUTE_NEW);
const remsId = computed(() => (isNew.value ? null : route.params.id || null));

const loading = ref(true);
const saving = ref(false);
const acting = ref(false);
const errorMsg = ref("");
const attempted = ref(false);

const request = ref(null);
const workspace = ref(null);
// The engagement as the SERVER last described it, re-read after each auto-save pass.
const engagementLive = ref(null);
// The workspace is refused to anyone the request is not about. Tracked so the setup section can say which
// of the two silences it is — "not yours to work" or "this request never had an engagement".
const workspaceDenied = ref(false);
const sendBacks = ref([]);
const additionalEntities = ref([]);
const cseOptions = ref([]);
const executiveOptions = ref([]);
const billingManagerOptions = ref([]);

const clientFieldsRef = ref(null);
const setupRef = ref(null);
const marketingRef = ref(null);
const commissionRef = ref(null);

// A hidden tab keeps its component (the panels are kept alive) but Vue clears its template ref. A save
// flushed from another tab still needs the instance, so the last one mounted is kept until a reload.
const keepInstance = (templateRef) => {
  let instance = null;
  watch(templateRef, (current) => { if (current) instance = current; });
  return () => templateRef.value || instance;
};
const setupTab = keepInstance(setupRef);
const marketingTab = keepInstance(marketingRef);
const commissionTab = keepInstance(commissionRef);

const conversationOpen = ref(false);
const emailLogOpen = ref(false);
const activityOpen = ref(false);
const editFormOpen = ref(false);
const submittedPanelRef = ref(null);
const sendOpen = ref(false);
const reminderOpen = ref(false);
const sendBackOpen = ref(false);

const blankClient = () => ({
  // The name as one string — composed from the parts below for an individual, and the legal name itself
  // for an organisation. It is what the request is identified by everywhere it is not being edited.
  clientName: "",
  // The name in PARTS, which is how the form asks for it: two boxes for a person, one for a company.
  clientFirstName: "",
  clientLastName: "",
  clientCorporateName: "",
  // The generational suffix, kept apart from the name — see ClientInformationFields for why.
  clientNameSuffix: "",
  // Hidden for now (remsFeatureFlags).
  clientMiddleName: "",
  customerEmail: "",
  customerMobileNumber: "",
  // The country picked for that number, ISO-2 ("CA"); null until one is picked or a number is typed.
  customerMobileCountryCode: null,
  type: "",
  existingClientReferenceId: null,
  // Set when the client is a Maconomy customer. The name, email and phone above are then Maconomy's,
  // shown but never sent: the request names the customer by this number alone.
  maconomyCustomerNumber: null
});
const clientForm = reactive(blankClient());
// The fields the page owns rather than a section.
const setupForm = reactive({ cseUserId: null, entityType: null, industry: null });

// ---- View vs Edit ----
// Two ways of looking at the same record: View renders every field as a label, Edit renders the controls.
const isEditing = computed(() => isNew.value || route.name === ROUTE_EDIT);

const engagement = computed(() => engagementLive.value || workspace.value?.engagement || null);
const engagementId = computed(() => engagement.value?.id || null);

// The engagement a brand-new request will get, so the setup tab has a shape to render before there is
// anything to write it to.
const newEngagement = Object.freeze({
  id: null,
  department: null,
  serviceLine: null,
  jobType: null,
  jobDescription: "",
  departmentDirector: null,
  engagementExecutive: null,
  billingManager: null,
  firstYearFeeEstimate: null,
  realizationPercentage: null,
  billingPeriod: null,
  billingProcessDescription: "",
  status: "Draft",
  marketingMethodIds: [],
  commissionSplits: [],
  audit: null,
  government: null,
  tax: null
});
// What the three engagement tabs are SEEDED from — deliberately the loaded workspace rather than the
// live view above, so a background re-read after an auto-save cannot overwrite a field mid-keystroke.
const setupEngagement = computed(() => (isNew.value ? newEngagement : workspace.value?.engagement || null));

// A request being created is a draft in every respect but existing, so the stage rules below read it as one.
const status = computed(() => (isNew.value ? REMS_STATUS.DRAFT : request.value?.status || ""));
const subtitle = computed(() =>
  [request.value?.remsNumber, request.value?.clientName].filter(Boolean).join(" — "));

const breadcrumbs = computed(() => [
  { label: "Home", icon: "o_home", to: "/" },
  { label: homeList.value.label, to: backTo.value },
  { label: isNew.value ? "New Request" : request.value?.remsNumber || "Request" }
]);
// Which list to go back to: the one this request is on now, which its status alone decides.
const homeList = computed(() => remsListOf(status.value));
const backTo = computed(() => homeList.value.to);

// ---- Who may touch what, by stage ----
const isInitiatorStage = computed(() =>
  [REMS_STATUS.DRAFT, REMS_STATUS.AWAITING_CUSTOMER, REMS_STATUS.RETURNED_TO_INITIATOR,
    REMS_STATUS.CHANGES_REQUESTED].includes(status.value));
const isAdminStage = computed(() =>
  [REMS_STATUS.ADMIN_REVIEW, REMS_STATUS.AWAITING_ADMIN_CONFIRMATION].includes(status.value));
// Sent back for rework — by the admin, or by the approvers declining a round. It sits with the initiator,
// but it has not left the admin's desk: they asked for the change, and they are the only route onward.
const isReworkStage = computed(() => REMS_REWORK_STATUSES.includes(status.value));
// Everything freezes once a round is open, and stays frozen once approved.
const frozen = computed(() =>
  [REMS_STATUS.PENDING_APPROVAL, REMS_STATUS.APPROVED].includes(status.value));

// An admin ROLE (Admin, Tenant Admin, Super Admin). Everybody holds the review permissions now, so the
// role is what tells the wider reach apart.
const isAdmin = seesAllRequests;
// Filing a brand-new client is a right of its own; without it the client block is search-only.
const canAddNewClient = computed(() => has(Permissions.RemsClientsCreate));

// The reviewer holding this request.
const assignedAdminId = computed(() => request.value?.assignedAdmin?.id || null);
// Raised by the reader, or for them: its review is then somebody else's, whatever role they hold.
const isOwnRequest = computed(() => isNew.value || !!request.value?.actions?.isOwnRequest);
// The server's answer to "is the setup mine at this stage" (RemsSetupAccess.CanWork): the initiator while
// it is with them, the reviewer holding it in review, an admin role around both — never the initiator in review.
const canWork = computed(() => isNew.value || !!request.value?.canWork);

// The client section belongs to the initiator while the request is theirs, and to its reviewer in review.
const canEditClient = computed(() => {
  if (frozen.value) return false;
  if (isAdminStage.value) return canWork.value;
  if (isReworkStage.value) return isAdmin.value;
  return isAdmin.value || isOwnRequest.value;
});
// The setup is what the rework IS, so it stays open to whoever the rework is with.
const canEditSetup = computed(() => !frozen.value && (isAdminStage.value || isInitiatorStage.value) && canWork.value);
// Whether there is anything on this page this user could change at this stage.
const canEditAnything = computed(() => canEditClient.value || canEditSetup.value);

// Whether the page has anything of its own to write. Same answer as above, kept separate because they are
// separate questions — one asks what this user may change, the other what the page's Save writes.
const canSaveForm = computed(() => canEditClient.value || canEditSetup.value);

// The intake form has gone out naming this client, at this address and number.
const clientLocked = computed(() => !isNew.value && status.value !== REMS_STATUS.DRAFT);
const entityTypeLocked = computed(() => !isNew.value && status.value !== REMS_STATUS.DRAFT);

const lockedReason = computed(() => {
  if (status.value === REMS_STATUS.PENDING_APPROVAL) {
    return "This request is with the approvers. Every field is read-only until they decide.";
  }
  if (status.value === REMS_STATUS.APPROVED) return "This engagement is approved and permanently read-only.";
  if (status.value === REMS_STATUS.AWAITING_CUSTOMER && !canEditClient.value) {
    return "The intake form is with the client.";
  }
  // Not the reader's at this stage: the server says why. One raised by the reader that they still hold
  // (picked up before the rule) can only be handed back.
  if (!isNew.value && !canWork.value && request.value?.workDeniedReason) {
    return canHandBack.value && isOwnRequest.value
      ? `${request.value.workDeniedReason} Hand it back so somebody else can pick it up.`
      : request.value.workDeniedReason;
  }
  return "";
});

const noEngagementNote = computed(() => (workspaceDenied.value
  ? "The engagement setup is with whoever the request is with — you can read the request itself above."
  : "This request has no engagement on file. It was raised before the setup moved onto this page."));

// ---- Actions available now ----
// None of them apply to a request that does not exist yet: they all act on a saved record.
// A client fills the intake form once. The server says which finishing move a draft gets: Submit to Client
// for a client with nothing on file, Submit for review for one whose intake is on file or on its way in on
// another request (then blocked, with the reason, until it is).
const canSendToClient = computed(() => !!request.value?.canSendToClient);
const canSubmitForReview = computed(() => !!request.value?.canSubmitForReview);
// The client's intake on file, whichever request it came in on; and whether THIS request reused it.
const intakeOnFile = computed(() => request.value?.intakeOnFile || null);
const intakeReused = computed(() => !!request.value?.intakeReused);
// An existing Maconomy customer with no intake on file: nothing is sent and there is nothing to show.
const intakeNotNeeded = computed(() => !isNew.value && !!request.value?.intakeNotNeeded);
const canCopy = computed(() => !isNew.value && !!request.value?.actions?.canCopy);
const canRemind = computed(() =>
  status.value === REMS_STATUS.AWAITING_CUSTOMER && has(Permissions.RemsFormsSend));
// There is a log to read once something has been emailed; before the intake link goes out it would open
// on nothing. The reminder inside it is gated separately, by the server.
const canReadEmailLog = computed(() =>
  !isNew.value && has(Permissions.RemsEmailLogRead) && emsFormActivity(request.value));

// The client's intake link, already resolved to an absolute URL. Non-empty only in the window the server
// hands it over in — the form is out with the client and unanswered — so the button gates on it directly.
const clientFormLink = computed(() => webUrl(request.value?.clientFormLink));

const copyClientFormLink = async () => {
  try {
    await navigator.clipboard.writeText(clientFormLink.value);
    notify.success("Client form link copied.");
  } catch {
    // Denied clipboard permission, or an insecure origin. Saying so beats a button that looks like it
    // worked — the Send COP dialog shows the same link on screen for copying by hand.
    notify.warning("Could not copy the link. Your browser blocked clipboard access.");
  }
};
const canReturnToAdmin = computed(() => isReworkStage.value && canWork.value);
// Both are moves only the reviewer HOLDING the request can make — returning it for rework and routing it
// to the approvers are the two ways it leaves their desk.
const canSendBack = computed(() => isAdminStage.value && canWork.value);
const canRouteForApproval = computed(() =>
  isAdminStage.value && canWork.value && has(Permissions.RemsApprovalsSend));

// Claiming the request — the server's answer: unclaimed, in review, and not the reader's own.
const canPickUp = computed(() => !isNew.value && !!request.value?.actions?.canPickUp);
// The holder's move alone, so never on a request nobody holds.
const canHandBack = computed(() =>
  !!assignedAdminId.value && assignedAdminId.value === auth.user?.userId && has(Permissions.RemsRequestsAssign));
// A Tenant Admin or Super Admin frees a request somebody else holds.
const canRelease = computed(() => !isNew.value && !!request.value?.actions?.canRelease);

const pickUp = async () => {
  // Asked the same way Hand back is, and for the same reason: this moves the request from everybody to one
  // person.
  const ok = await confirm({
    title: "Pick this request up",
    message: "The request becomes yours to review and its engagement setup opens for you to work. Nobody else " +
      "can take it while you hold it — Hand back is what returns it to the queue. Continue?",
    confirmLabel: "Pick up"
  });
  if (!ok) return;
  acting.value = true;
  try {
    await remsApi.pickUp(remsId.value);
    notify.success(`${request.value?.remsNumber || "This request"} is yours. Its engagement setup is now open to you.`);
  } catch (err) {
    // Most often "somebody else got there first" — the reload below is what shows who.
    notify.error(getApiErrorMessage(err));
  } finally {
    acting.value = false;
    await load();
  }
};

const handBack = async () => {
  const ok = await confirm({
    title: "Hand back to the queue",
    message: "This puts the request back in COP Review as waiting for pickup, and its engagement setup " +
      "goes read-only to you. Anybody but its initiator can take it from there. Continue?",
    confirmLabel: "Hand back"
  });
  if (!ok) return;
  acting.value = true;
  try {
    await flushSaves();
    await remsApi.handBack(remsId.value);
    notify.success("Handed back. It is waiting for pickup again.");
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    acting.value = false;
    await load();
  }
};

const release = async () => {
  const holder = request.value?.assignedAdmin?.name || "its reviewer";
  const ok = await confirm({
    title: "Release to the queue",
    message: `This takes the request from ${holder} and puts it back in COP Review as waiting for pickup. ` +
      `${holder} is notified. Continue?`,
    confirmLabel: "Release"
  });
  if (!ok) return;
  acting.value = true;
  try {
    await remsApi.release(remsId.value);
    notify.success("Released. It is waiting for pickup again.");
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    acting.value = false;
    await load();
  }
};

// The lighter of the two completeness bars: enough to ask the client for their details.
const round2 = (n) => Math.round(n * 100) / 100;
const commissionTotal = computed(() => round2(
  (engagement.value?.commissionSplits || []).reduce((sum, s) => sum + (Number(s.percentage) || 0), 0)));
const commissionCount = computed(() => (engagement.value?.commissionSplits || []).length);
// Commission is optional; a split somebody started has to come to 100%.
const commissionAllocated = computed(() => !commissionCount.value || commissionTotal.value === 100);

// A part the page could not write, refused by the server or not fillable yet, holds the send: the server
// would send what it holds, not what is on screen.
const saveBlocked = computed(() => saveState.value === "blocked" || saveState.value === "error");

const readyToSend = computed(() =>
  !!clientForm.customerEmail?.trim() && !!setupForm.cseUserId && !!setupForm.entityType &&
  !!setupForm.industry && commissionAllocated.value && !saveBlocked.value);
const sendBlockedReason = computed(() => {
  if (saveBlocked.value) {
    return `Not sent while a change is unsaved — ${(saveMessage.value || "see the save status above").replace(/\.$/, "")}.`;
  }
  if (!clientForm.customerEmail?.trim()) {
    return clientForm.maconomyCustomerNumber
      ? "Maconomy holds no email address for this customer. Add one in Maconomy, then refresh the client."
      : "The client has no email address to send the form to.";
  }
  if (!setupForm.cseUserId) return "Choose a CSE first — it is under Client Information.";
  if (!setupForm.entityType) {
    return "Choose an entity type under Client Information — it decides what the client is asked.";
  }
  // Required now, where it used to be optional. It is how the engagement is classified and reported on,
  // and a client whose trade nobody recorded at intake is one nobody goes back and records it for.
  if (!setupForm.industry) {
    return "Choose an industry under Client Information — the Entity Type beside it narrows the list.";
  }
  if (!commissionAllocated.value) {
    return `Commission totals ${commissionTotal.value}% — the recipients under Commission must add ` +
      "up to 100% before this request can be sent to the client.";
  }
  return "";
});

// Whether the client has answered — what puts their form in the left pane. The workspace's client is no
// signal: a request has one from its first save; the submission state is set only once the form is in.
const hasSubmission = computed(() => request.value?.clientSubmissionState === "Submitted");
// The form is out with the client, unanswered.
const formOut = computed(() => !isNew.value && !!request.value?.formSent && !hasSubmission.value);

// ---- The intake pane ----
// Shown whenever there is an intake to show, in BOTH modes: a submission (this request's own, or the
// client's on file, carried over); the client's on-file answers on a returning client's draft, read-only;
// or, while the form is out with them, whatever they have saved so far.
const showSubmittedPane = computed(() =>
  !isNew.value && !intakeNotNeeded.value && (hasSubmission.value || formOut.value ||
    (!!intakeOnFile.value && status.value === REMS_STATUS.DRAFT)));

// The form is out and THIS caller may complete it for the client — the server's answer: the initiator, the
// CSE, the REMS Admins and the elevated roles.
const completingIntake = computed(() => formOut.value && !!request.value?.canCompleteIntake);

// Whether the client's answers are this caller's to write: the reviewer holding the request (or an admin
// role) corrects a submission; the people on the request complete a form that is out. Nobody touches a
// returning client's on-file answers on a draft.
const canEditSubmission = computed(() =>
  showSubmittedPane.value && !frozen.value &&
  (hasSubmission.value ? !!request.value?.canCorrectIntake : completingIntake.value));

// Whether the form has anything for this user at all: a section to edit, or a move to make. The lists
// offer Edit / Manage on the server's twin of this answer; this is what sends a reader with neither back
// to the read-only page.
const canManage = computed(() =>
  canEditAnything.value || canEditSubmission.value || canPickUp.value || canHandBack.value ||
  canSendBack.value || canReturnToAdmin.value || canSendToClient.value || canSubmitForReview.value ||
  canRemind.value || canRelease.value);

// Submit for review wants what Submit to Client wants, less the email the form needs — and the client's
// intake on file, which the server alone knows.
const submitForReviewBlockedReason = computed(() => {
  // First: the server's reason is about the client it last saved, who may not be the one on screen.
  if (saveBlocked.value) {
    return `Not submitted while a change is unsaved — ${(saveMessage.value || "see the save status above").replace(/\.$/, "")}.`;
  }
  if (request.value?.submitForReviewBlockedReason) return request.value.submitForReviewBlockedReason;
  if (!setupForm.cseUserId) return "Choose a CSE first — it is under Client Information.";
  if (!setupForm.entityType) return "Choose an entity type under Client Information.";
  if (!setupForm.industry) return "Choose an industry under Client Information.";
  if (!commissionAllocated.value) {
    return `Commission totals ${commissionTotal.value}% — the recipients under Commission must add up to 100% first.`;
  }
  return "";
});
const readyToSubmitForReview = computed(() => !submitForReviewBlockedReason.value);

// The pane's title and caption: whose answers these are, and where they stand.
const paneTitle = computed(() => (hasSubmission.value
  ? "Submitted COP Form"
  : formOut.value ? "COP Form — with the client" : "Intake on file"));

const onFileWhere = (onFile) =>
  `${onFile.remsNumber ? ` via ${onFile.remsNumber}` : ""}${onFile.completedBy ? ` by ${onFile.completedBy}` : ""}`;

const submittedNote = computed(() => {
  const onFile = intakeOnFile.value;
  if (formOut.value) {
    return completingIntake.value
      ? "The client has not answered yet. Complete the form for them, or wait."
      : "The client has not answered yet.";
  }
  if (!hasSubmission.value && onFile) {
    return `Intake on file — submitted on ${dateFmt.formatDateTime(onFile.submittedOnUtc)}${onFileWhere(onFile)}. ` +
      "It is not sent again.";
  }
  const corrections = isEditing.value && canEditSubmission.value
    ? " Corrections are recorded against whoever makes them."
    : "";
  if (intakeReused.value && onFile) {
    return `The client's intake on file, carried over${onFile.remsNumber ? ` from ${onFile.remsNumber}` : ""}; ` +
      `no form was sent.${corrections}`;
  }
  return corrections
    ? `What the client submitted.${corrections}`
    : "Read-only snapshot of exactly what the client submitted.";
});

const editFormHint = computed(() => (completingIntake.value
  ? "Fill in the client's answers for them. Saving submits the form on their behalf and moves the request " +
    "to COP Review."
  : "Correct what the client submitted. The change is recorded against your name; the client is not asked again."));

// A correction replaces the stored snapshot, so the pane behind the dialog re-reads it; a completion moves
// the request on, so the whole page does.
const onSubmissionSaved = async () => {
  if (completingIntake.value) {
    await load();
    return;
  }
  submittedPanelRef.value?.reload();
};

// 40 / 60 — the left pane is a record to consult, the right one is the work.
const DEFAULT_SPLIT = 40;
const MIN_SPLIT = 25;
const MAX_SPLIT = 65;
const SPLIT_KEY = "rems.request.splitPct";

const clampSplit = (pct) => Math.min(MAX_SPLIT, Math.max(MIN_SPLIT, pct));

const readStoredSplit = () => {
  try {
    const stored = Number(window.localStorage.getItem(SPLIT_KEY));
    // Clamped on the way in as well as on the way out: what comes back is whatever is in that browser's
    // storage.
    return Number.isFinite(stored) && stored > 0 ? clampSplit(stored) : DEFAULT_SPLIT;
  } catch {
    // Private windows and blocked site data throw on the accessor itself. The default is a fine answer.
    return DEFAULT_SPLIT;
  }
};

const workRef = ref(null);
const splitPct = ref(readStoredSplit());

const setSplit = (pct) => {
  splitPct.value = clampSplit(pct);
  try {
    window.localStorage.setItem(SPLIT_KEY, String(splitPct.value));
  } catch { /* nothing to do — the pane simply starts at the default next time */ }
};

// Pointer events rather than mouse: the same handler then covers a trackpad, a touch screen and a pen,
// and setPointerCapture keeps the drag alive when the pointer outruns the four-pixel gutter.
const startDrag = (event) => {
  const box = workRef.value?.getBoundingClientRect();
  if (!box?.width) return;
  event.preventDefault();
  const target = event.currentTarget;
  target.setPointerCapture?.(event.pointerId);

  const move = (e) => setSplit(((e.clientX - box.left) / box.width) * 100);
  const stop = () => {
    // Throws NotFoundError when the pointer is already gone, which is exactly the case a pointercancel
    // reports — and the listeners below still have to come off either way.
    try { target.releasePointerCapture?.(event.pointerId); } catch { /* already released */ }
    target.removeEventListener("pointermove", move);
    target.removeEventListener("pointerup", stop);
    target.removeEventListener("pointercancel", stop);
    document.body.classList.remove("rf-dragging");
  };

  // On the gutter itself, which holds the capture — a listener on the document would keep firing after
  // the page navigated away mid-drag.
  target.addEventListener("pointermove", move);
  target.addEventListener("pointerup", stop);
  target.addEventListener("pointercancel", stop);
  // Stops the drag from selecting the text it passes over, and keeps the resize cursor throughout.
  document.body.classList.add("rf-dragging");
};

const onGutterKey = (event) => {
  const step = event.shiftKey ? 10 : 2;
  if (event.key === "ArrowLeft") setSplit(splitPct.value - step);
  else if (event.key === "ArrowRight") setSplit(splitPct.value + step);
  else if (event.key === "Home") setSplit(DEFAULT_SPLIT);
  else return;
  event.preventDefault();
};
const marketingComplete = computed(() => (engagement.value?.marketingMethodIds?.length || 0) > 0);
const openSendBack = computed(() => sendBacks.value.find((s) => !s.resolvedOnUtc) || null);
const declinedReasons = ref([]);

const cseHint = computed(() => (cseOptions.value.length
  ? ""
  : "Nobody holds the \"CSE\" role — assign it on a user's page in Administration → Users."));

// ---- The Approval section ----
// Not before the client has answered: the round is run on their intake, so until the form is in there is
// nothing here to route or to read. From then on the approver list is its reviewer's and the admin roles';
// everybody else on the request reads the note and the rounds.
const ROUND_OPENED = ["PendingApproval", "Approved", "Rejected"];
const approvalStarted = computed(() => ROUND_OPENED.includes(engagement.value?.status));
const canManageApproval = computed(() =>
  isAdmin.value || (!!assignedAdminId.value && assignedAdminId.value === auth.user?.userId));
// Submitted once the request has moved past the two stages that come before the client answers.
const intakeSubmitted = computed(() =>
  !isNew.value && ![REMS_STATUS.DRAFT, REMS_STATUS.AWAITING_CUSTOMER].includes(status.value));
const showApprovalSection = computed(() =>
  !!engagement.value && intakeSubmitted.value && (canManageApproval.value || approvalStarted.value));
// The read-only page shows the section to everyone from the same point: the rounds are the firm's to
// read, and before the first one the note says whose move it is.
const showApprovalOnView = computed(() => !!engagement.value && intakeSubmitted.value);

const approvalNote = computed(() => {
  const s = engagement.value?.status;
  if (s === "PendingApproval") return "This engagement is with its approvers. You will be notified when they decide.";
  if (s === "Approved") return "This engagement is fully approved.";
  if (s === "Rejected") {
    return "The approvers declined and the setup is back with its initiator. Once revised, it is returned to the reviewer.";
  }
  return isOwnRequest.value
    ? "Whoever picks this request up on COP Review sends it for approval. You raised it, so that is somebody else."
    : "Its reviewer sends this for approval once the client's intake has been reviewed.";
});

// ---- Tabs (create / edit) ----
// The form is filled in one part at a time; the read-only page lays the same parts out as sections.
const TABS = [
  { name: "client", label: "Client Information", icon: "o_person" },
  { name: "setup", label: "Engagement Setup", icon: "o_work" },
  { name: "marketing", label: "Marketing", icon: "o_campaign" },
  { name: "commission", label: "Commission", icon: "o_payments" },
  { name: "approval", label: "Approval", icon: "o_approval" }
];

const tabs = computed(() => {
  const shown = {
    client: true,
    setup: true,
    marketing: !!setupEngagement.value,
    commission: !!setupEngagement.value,
    approval: showApprovalSection.value
  };
  return TABS.filter((t) => shown[t.name]).map((t) => ({
    ...t,
    // Everything past the first tab is written against a request id, and a request being composed has
    // none until its first save.
    disable: isNew.value && t.name !== "client"
  }));
});

// What the greyed-out tabs mean, for the one state in which they are greyed out.
const tabsNote = computed(() => (isNew.value
  ? "Start with the client. Saving this first tab files the request as a draft, which is what the " +
    "remaining tabs are filled against — and from that point everything you type saves itself."
  : ""));

// Held in the URL, so a reload or a shared link comes back to the tab that was open.
const tab = computed({
  get: () => {
    const wanted = route.query.tab;
    return tabs.value.some((t) => t.name === wanted && !t.disable) ? wanted : "client";
  },
  set: (name) => {
    router.replace({ query: { ...route.query, tab: name === "client" ? undefined : name } });
  }
});

// ---- Stepping through the tabs ----
// The strip is the map; these are the path through it, so nobody has to know which tab comes next.
const goTab = (name) => { tab.value = name; };

const stepTab = (delta) => {
  const list = tabs.value;
  for (let i = list.findIndex((t) => t.name === tab.value) + delta; i >= 0 && i < list.length; i += delta) {
    if (!list[i].disable) return list[i];
  }
  return null;
};
const prevTab = computed(() => stepTab(-1));
const nextTab = computed(() => stepTab(1));

// Where the initiator's own work ends. What lies past Commission is somebody else's: the approvers' round.
const FINISH_TAB = "commission";
const hasFinishTab = computed(() =>
  isEditing.value && tabs.value.some((t) => t.name === FINISH_TAB && !t.disable));
// Only where there is something to finish WITH — Submit to Client, or on a copy Submit for review, is the
// whole of finishing here.
const atFinishTab = computed(() =>
  tab.value === FINISH_TAB && (canSendToClient.value || canSubmitForReview.value));
// Finishing does not REPLACE stepping on.
const showNext = computed(() => !!nextTab.value);

// ---- View mode: the same fields, as a record rather than a form ----
// Resolved through the same option lists the pickers use, so a code the tenant has relabelled reads the
// same in both modes — and an unknown code shows itself rather than rendering blank.
const labelOf = (options, value) =>
  (value ? options.find((o) => o.value === value)?.label || value : "");

const nameOf = (options, id) => (id ? options.find((o) => o.value === id)?.label || "" : "");

const currency = (v) =>
  (v === null || v === undefined || v === "" ? "" : `$${Number(v).toLocaleString()}`);

// Calendar dates read MM/DD/YYYY and are never timezone-shifted — see formatDateOnly.
const dateOnly = (v) => formatDateOnly(v, "");

// Marketing options arrive grouped for the picker; flattened here to turn stored ids back into labels.
const marketingLabels = computed(() => {
  const byId = new Map();
  (marketingGroups.value || []).forEach((g) => (g.items || []).forEach((i) => byId.set(i.value, i.label)));
  return (engagement.value?.marketingMethodIds || []).map((id) => byId.get(id) || id);
});

const commissionLabels = computed(() =>
  (engagement.value?.commissionSplits || [])
    .map((s) => `${s.employee?.name || nameOf(cseOptions.value, s.employee?.id)} — ${s.percentage}%`));

const clientRows = computed(() => [
  // Read as one name, the particle after it — the pair is edited as two boxes because they are two
  // different things to store, not because they are two things about the client.
  { label: "Client", value: clientForm.clientName, suffix: clientForm.clientNameSuffix || "" },
  // Only where there is one: a client typed into the portal has no Maconomy number to show.
  ...(clientForm.maconomyCustomerNumber
    ? [{ label: "Maconomy Client", value: clientForm.maconomyCustomerNumber }]
    : []),
  { label: "Entity Type", value: labelOf(entityTypeOptions.value, setupForm.entityType) },
  { label: "Client Email Address", value: clientForm.customerEmail },
  { label: "Client Phone Number", value: formatPhone(clientForm.customerMobileNumber) },
  { label: "Relationship to THF", value: labelOf(typeOptions.value, clientForm.type) },
  { label: "Industry", value: labelOf(industryOptions.value, setupForm.industry) },
  // Whose client this is. Read here rather than under the engagement setup, which is where it is asked.
  { label: "CSE", value: nameOf(cseChoices.value, setupForm.cseUserId) },
  // Read off the request rather than a picker: nobody chooses this, somebody picks the request up. Empty
  // until one does, and the badge in the header is what says the request is waiting for that.
  { label: "Picked Up By", value: request.value?.assignedAdmin?.name || "" },
  // "Message from Partner" is not asked for any more, so this shows only on the older requests that
  // carry one — dropping the row outright would hide text somebody wrote and nothing else displays.
  {
    label: "Message from Partner",
    value: request.value?.description,
    wide: true,
    html: true,
    hideWhenEmpty: true
  },
  {
    label: "Attachments",
    value: (request.value?.files || []).map((f) => f.fileName).filter(Boolean),
    wide: true
  }
]);

const setupRows = computed(() => {
  const e = engagement.value;
  if (!e) return [];
  // The money, or why it is not there: the server withholds it from a reader the request is not with, as
  // the approval packet does for every approver but the Department Director.
  const withheld = e.financialsRestricted ? "Reserved for the people on this request" : "";
  const money = (v) => withheld || currency(v);
  // The same sequence the form is filled in, so reading a request and typing one describe it in the same
  // order.
  return [
    { label: "Department", value: labelOf(departmentOptions.value, e.department) },
    { label: "Department Director", value: e.departmentDirector?.name },
    { label: "Service Line", value: labelOf(serviceLineOptions.value, e.serviceLine) },
    { label: "Job Type", value: labelOf(jobTypeOptions.value, e.jobType) },
    // Optional, so shown only where somebody wrote one.
    { label: "Job Description", value: e.jobDescription, hideWhenEmpty: true },
    { label: "Engagement Executive", value: e.engagementExecutive?.name },
    { label: "Billing Manager", value: e.billingManager?.name },
    // Every row from here down is asked of some departments and not others, so the summary asks the same
    // questions the form did.
    ...(isAssuranceDepartment(e.department)
      ? [{ label: "Engagement Fee", value: money(e.engagementFee) }]
      : isGcsDepartment(e.department)
        ? []
        : [{ label: "First-Year Fee Estimate", value: money(e.firstYearFeeEstimate) }]),
    {
      label: "% Realization",
      value: withheld || (e.realizationPercentage == null ? "" : `${e.realizationPercentage}%`)
    },
    ...(isCasDepartment(e.department)
      ? [
        { label: "Billing Frequency", value: labelOf(billingPeriodOptions.value, e.billingPeriod) },
        { label: "Description of Billing Process", value: e.billingProcessDescription, wide: true }
      ]
      : []),
    ...(isAssuranceDepartment(e.department)
      ? [
        { label: "Fiscal Year End of Client", value: dateOnly(e.audit?.clientFiscalYearEnd) }
      ]
      : []),
    ...(isGcsDepartment(e.department)
      ? [
        { label: "Purchase Order No.", value: e.government?.purchaseOrderNumber },
        { label: "Purchase Order Amount", value: money(e.government?.purchaseOrderAmount) },
        { label: "PO Beginning Date", value: dateOnly(e.government?.purchaseOrderStartDate) },
        { label: "PO Ending Date", value: dateOnly(e.government?.purchaseOrderEndDate) },
        { label: "Purchase Order", value: e.government?.purchaseOrderMediaId ? "On file" : "Not yet provided" },
        // The rate card, one "level: rate" per entry. Read by the label the API resolved off the same list
        // the picker uses, so a level since retired from it still has a name.
        ...(SHOW_BILL_RATES
          ? [{
            label: "Bill Rate by Personnel Level",
            value: withheld || (e.government?.personnelRates || []).map((r) =>
              `${r.personnelLevelLabel || labelOf(personnelLevelOptions.value, r.personnelLevel)}: ${currency(r.billRatePerHour)}/hr`),
            wide: true
          }]
          : [])
      ]
      : []),
    ...(isTaxDepartment(e.department)
      ? [
        { label: "Fiscal Year End", value: dateOnly(e.tax?.fiscalYearEnd) },
        { label: "Original Due Date", value: dateOnly(e.tax?.originalDueDate) },
        { label: "First Extension Due Date", value: dateOnly(e.tax?.firstExtensionDueDate) }
      ]
      : []),
    // The remaining conditional blocks say nothing when they do not apply, so they are hidden rather than
    // shown empty — unlike the fields above, where blank IS the record.
    { label: "Contract Number", value: e.government?.contractNumber, hideWhenEmpty: true },
    {
      label: "Signed Client Acceptance Form",
      value: requiresClientAcceptanceForm(e.department)
        ? (e.audit?.clientAcceptanceFormMediaId ? "On file" : "Not yet provided")
        : "",
      hideWhenEmpty: true
    }
  ];
});

const marketingRows = computed(() => [{ label: "Marketing", value: marketingLabels.value, wide: true }]);
const commissionRows = computed(() => [{ label: "Commission", value: commissionLabels.value, wide: true }]);

// ---- Load ----
// The CSE picker is scoped to the ROLE of the same name, held on the user's own page. The Engagement
// Executive and Billing Manager pickers offer every user except Tenant Admins and Super Admins.

const toOptions = (rows) => (rows || []).map((r) => ({ label: r.name, value: r.id }));

// The unscoped admin list is not fetched any more: it fed the "Assign to Admin" picker, and every picker
// left here names the seat it fills.
const loadPickers = async () => {
  const [cse, staff, policy] = await Promise.all([
    remsApi.admins(REMS_SEAT_ROLES.CSE).catch(() => []),
    remsApi.staff().catch(() => []),
    remsApi.approvalPolicy().catch(() => null)
  ]);
  cseOptions.value = toOptions(cse);
  executiveOptions.value = toOptions(staff);
  billingManagerOptions.value = toOptions(staff);
  approvalPolicy.value = policy;
};

// A seat's picker offers whoever may be put in it now; whoever is already IN the seat may have dropped
// off that list since, and still has to read as a name rather than as an id. Commission keeps the bare list.
const withCurrent = (options, current, note) => {
  if (!current?.id || options.some((o) => o.value === current.id)) return options;
  const label = options.length ? `${current.name} (${note})` : current.name || current.id;
  return [...options, { label, value: current.id }];
};
const cseChoices = computed(() => withCurrent(cseOptions.value, request.value?.cse, "no longer an active CSE"));
const executiveChoices = computed(() =>
  withCurrent(executiveOptions.value, engagement.value?.engagementExecutive, "no longer offered"));
const billingManagerChoices = computed(() =>
  withCurrent(billingManagerOptions.value, engagement.value?.billingManager, "no longer offered"));

// ---- STATIC-APPROVAL-POLICY ----
// The seats on this request approve at their own stage and may not also be paid commission, so the
// Commission tab greys them out, each with the reason. Read off the LIVE engagement: the director follows
// the department, which may have been picked a moment ago on the Setup tab. With the policy unread, the
// seats the page knows are still kept out rather than offered and then refused by the server.
const approvalPolicy = ref(null);
const reservedCommissionRecipients = computed(() => {
  const policy = approvalPolicy.value;
  if (policy && !policy.staticRouting) return [];
  const live = engagement.value;
  const mappedDirector = (workspace.value?.departmentDirectors || [])
    .find((d) => d.department === live?.department)?.director?.id;
  const seats = [
    [setupForm.cseUserId, "CSE"],
    [live?.departmentDirector?.id, "Department Director"],
    [mappedDirector, "Department Director"],
    ...(policy?.managingShareholders || []).map((s) => [s.id, "Managing Shareholder"])
  ];
  const reserved = [];
  for (const [id, seat] of seats) {
    if (id && !reserved.some((r) => r.id === id)) reserved.push({ id, reason: `${seat}, approves this request` });
  }
  return reserved;
});

// The CSE, the Entity Type and the Industry as they were picked BEFORE the request existed.
let pendingSetupPick = null;

const seedForms = (detail, ws) => {
  // The composed name — "Smith John Jr." for a person, the legal name for an organisation. The form
  // splits it back into its parts for an individual; for an organisation it is the name whole.
  clientForm.clientName = detail.clientName ?? "";
  clientForm.clientFirstName = detail.clientFirstName || "";
  clientForm.clientLastName = detail.clientLastName || "";
  clientForm.clientCorporateName = detail.clientCorporateName || "";
  clientForm.clientNameSuffix = detail.clientNameSuffix || "";
  clientForm.clientMiddleName = detail.clientMiddleName || "";
  clientForm.customerEmail = detail.customerEmail || "";
  clientForm.customerMobileNumber = detail.customerMobileNumber || "";
  clientForm.customerMobileCountryCode = detail.customerMobileCountryCode || null;
  clientForm.type = detail.type || "";
  clientForm.existingClientReferenceId = detail.existingClientReferenceId || null;
  clientForm.maconomyCustomerNumber = detail.maconomyCustomerNumber || null;
  setupForm.cseUserId = detail.cse?.id || pendingSetupPick?.cseUserId || null;
  setupForm.entityType =
    ws?.entityType || detail.entityType || pendingSetupPick?.entityType || null;
  setupForm.industry = ws?.engagement?.industry || pendingSetupPick?.industry || null;
};

// The reasons behind the LAST failed round, so the initiator sees what to fix without opening history.
const loadDeclineReasons = async (id) => {
  if (!id || status.value !== REMS_STATUS.CHANGES_REQUESTED) return [];
  const rounds = await remsApi.approvalHistory(id).catch(() => []);
  const last = rounds.find((r) => r.status === "Rejected");
  return (last?.decisions || [])
    .filter((d) => d.status === "Rejected" && d.reason)
    .map((d) => `${d.approver} (${approverRoleLabel(d.role)}): ${d.reason}`);
};

// The engagement as the server now holds it, WITHOUT re-seeding the sections from it — read after the page's
// own writes so the approval section and the send-for-approval gate follow what actually landed.
const refreshEngagement = async () => {
  if (isNew.value || !remsId.value) return;
  const ws = await remsApi.engagement(remsId.value).catch(() => null);
  if (ws) engagementLive.value = ws.engagement || null;
};

// ---- What the page writes ----
// Whether a client has been settled on: one on file, or a new one being described. The form says which
// while it is open; a request read without it open is judged by the name it carries.
const clientChosen = () => {
  if (clientForm.existingClientReferenceId || clientForm.maconomyCustomerNumber) return true;
  const fields = clientFieldsRef.value;
  return fields ? !!fields.addingNew : !!clientForm.clientName?.trim();
};

// The client half, which is what the API requires to accept a request at all. Top to bottom, as the section
// reads: who the client is, what kind of entity they are, then what they are called.
const clientProblem = () => {
  if (!clientChosen()) {
    return canAddNewClient.value
      ? "Search for the client, or add a new one."
      : "Search for the client and pick them from the results.";
  }
  if (!phonesValid.value) return "The client phone number is incomplete or not valid for its country.";
  if (!setupForm.entityType) return "Choose an entity type — it decides what the client is asked.";
  // A Maconomy customer's name and email are Maconomy's to hold: nothing here is asked for or checked.
  // One with no email can still be filed as a draft; sending is what waits for the address.
  if (clientForm.maconomyCustomerNumber) {
    return clientForm.type ? "" : "Choose how this referral relates to THF's records.";
  }
  // Each of the two, because a surname on its own composes into a name that would otherwise pass.
  if (isIndividualEntityType(setupForm.entityType)) {
    if (!clientForm.clientFirstName?.trim() || !clientForm.clientLastName?.trim()) {
      return "Give the client's first and last name.";
    }
  } else if (!clientForm.clientName?.trim()) {
    return "Give the client's name.";
  }
  if (!clientForm.type) return "Choose how this referral relates to THF's records.";
  // The email, specifically.
  if (!clientForm.customerEmail?.trim()) {
    return "Give the client's email address — the intake form is emailed to them.";
  }
  return "";
};

// The rest of the client section, written by endpoints of its own once the request exists. Every field here is
// marked required on the form, so filing the draft asks for all of them rather than only the ones the
// create endpoint happens to check.
const setupProblem = () => {
  if (!setupForm.entityType) return "Choose an entity type — it decides what the client is asked.";
  if (!setupForm.industry) return "Choose the industry this client is in.";
  if (!setupForm.cseUserId) return "Choose a CSE — the client relationship needs an owner.";
  return "";
};

const createProblem = () => clientProblem() || setupProblem();

// No `description`: "Message from Partner" is not on the form, and leaving the field out of the payload is
// what preserves it — the endpoint reads an omitted field as "leave this alone".
const clientPayload = () => (clientForm.maconomyCustomerNumber ? maconomyClientPayload() : typedClientPayload());

// A Maconomy customer is named by number and nothing else: what is on screen about them was read from
// Maconomy, and sending it back would be asking the portal to keep a copy.
const maconomyClientPayload = () => ({
  type: clientForm.type,
  maconomyCustomerNumber: clientForm.maconomyCustomerNumber
});

const typedClientPayload = () => ({
  type: clientForm.type,
  clientName: clientForm.clientName,
  // The PARTS, so the server does not have to guess where a name splits.
  clientFirstName: clientForm.clientFirstName || "",
  clientLastName: clientForm.clientLastName || "",
  clientCorporateName: clientForm.clientCorporateName || "",
  clientNameSuffix: clientForm.clientNameSuffix || "",
  // Not sent while the box is hidden: an omitted middle name leaves the record's alone.
  ...(SHOW_MIDDLE_NAME ? { clientMiddleName: (clientForm.clientMiddleName || "").trim() } : {}),
  customerEmail: clientForm.customerEmail || null,
  customerMobileNumber: clientForm.customerMobileNumber || null,
  customerMobileCountryCode: clientForm.customerMobileCountryCode || null,
  existingClientReferenceId: clientForm.existingClientReferenceId || null
});

// ---- Auto-save ----
// Everything after the first save writes itself, part by part, in the order the records depend on each
// other: the request, then the CSE + entity type on its intake form.
const autoSaveOn = computed(() =>
  !isNew.value && !!remsId.value && isEditing.value && canSaveForm.value);

// What the request said last time the page read or wrote it. Compared before a write so opening a record,
// touching nothing, and leaving it does not file a save of the identical thing.
let clientBaseline = "";
const clientSnapshot = () => JSON.stringify(clientPayload());

// Whether the client on screen has reached the server. The entity type is checked against the client
// the server holds, so it waits for them rather than being judged against the one just replaced.
let clientUnsaved = false;

const {
  state: saveState, message: saveMessage, pending: savePending,
  mark: markDirty, flush: flushSaves, suspend: suspendSaves, resume: resumeSaves, reset: resetSaves
} = useAutoSave({
  client: async () => {
    if (!canEditClient.value) return "";
    const problem = clientProblem();
    if (problem) {
      // The chip says the client cannot be saved; this is what points at the field that is why.
      attempted.value = true;
      clientUnsaved = true;
      return problem;
    }

    // The fields and the attachments are marked by the same flag but are two different writes, and
    // either can be the only one there is — a file picked with nothing retyped must still upload.
    if (clientSnapshot() !== clientBaseline) {
      clientUnsaved = true;
      const payload = clientPayload();
      request.value = await remsApi.update(remsId.value, {
        ...payload,
        // A null reference reads as "leave the link alone", so taking it off is said out loud. A Maconomy
        // customer is linked by number, with no reference to take off.
        clearExistingClientReference: !payload.existingClientReferenceId && !payload.maconomyCustomerNumber
      });
      clientBaseline = JSON.stringify(payload);
    }
    clientUnsaved = false;
    // Uploaded now rather than on selection, so the files land on a request that exists.
    const mediaIds = (await clientFieldsRef.value?.uploadAttachments(remsId.value)) || [];
    if (mediaIds.length) request.value = await remsApi.addFiles(remsId.value, mediaIds);
    return "";
  },
  form: async () => {
    if (!canEditSetup.value) return "";
    // CSE and Entity Type live on the COP form record, which is what the client's link is minted from
    // (`entityType` on the wire).
    if (!setupForm.cseUserId || !setupForm.entityType) {
      return setupForm.entityType
        ? "The CSE and the Entity Type are saved together — choose a CSE under Client Information."
        : "The CSE and the Entity Type are saved together — choose an Entity Type under Client Information.";
    }
    if (clientUnsaved) return "The entity type is saved once the client above it is complete.";
    const screen = await remsApi.saveForm(remsId.value, {
      cseUserId: setupForm.cseUserId,
      entityType: setupForm.entityType
    });
    // The CSE is the client's: where the server kept theirs, the box follows.
    if (screen?.cse?.id && screen.cse.id !== setupForm.cseUserId) setupForm.cseUserId = screen.cse.id;
    return "";
  },
  // The client's trade.
  industry: async () => {
    if (!canEditSetup.value || !engagementId.value) return "";
    // Empty string, not null — the endpoint reads null as "leave this field alone", so clearing the
    // picker has to say so out loud or the old value comes back on the next read.
    await remsApi.updateEngagement(engagementId.value, { industry: setupForm.industry ?? "" });
    return "";
  },
  // Only a request raised before engagements existed has none, and there is nowhere to put the setup for
  // one of those. Every request created since has one — raised in the same transaction as the request.
  setup: async () => {
    if (!canEditSetup.value || !engagementId.value) return "";
    await setupTab()?.saveSetup(engagementId.value, remsId.value);
    return "";
  },
  marketing: async () => {
    if (!canEditSetup.value || !engagementId.value) return "";
    return (await marketingTab()?.saveMarketing(engagementId.value)) || "";
  },
  commission: async () => {
    if (!canEditSetup.value || !engagementId.value) return "";
    await commissionTab()?.saveCommission(engagementId.value);
    return "";
  }
}, {
  enabled: () => autoSaveOn.value,
  onSaved: refreshEngagement
});

// The state the page owns itself. The tabs below own theirs and announce it (@change).
watch(clientForm, () => markDirty("client"), { deep: true });
// `setupForm` is two writes, so it is two flags rather than one deep watcher: the CSE and the entity type
// go to the COP form record together, the industry to the engagement.
watch([() => setupForm.cseUserId, () => setupForm.entityType], () => markDirty("form"));
watch(() => setupForm.industry, () => markDirty("industry"));

const saveChip = computed(() => ({
  saving: { tone: "busy", icon: "o_sync", text: "Saving…" },
  saved: { tone: "ok", icon: "o_cloud_done", text: "All changes saved" },
  pending: { tone: "busy", icon: "o_edit", text: "Unsaved changes" },
  blocked: { tone: "warn", icon: "o_pending", text: "Not saved yet" },
  // A save the API refused is something to put right (warn); one that failed is an error (bad).
  error: { tone: isRefusalMessage(saveMessage.value) ? "warn" : "bad", icon: "o_cloud_off", text: "Not saved" }
}[saveState.value] || { tone: "idle", icon: "o_cloud_sync", text: "Saves as you type" }));

// Said out loud as well as in the chip: a refused save nobody noticed is how a request went to the client
// without the recipients typed on the Commission tab. Once per problem, until something saves.
let announced = "";
let announcements = 0;
const sayUnsaved = (force = false) => {
  const message = saveMessage.value;
  if (!message || (!force && message === announced)) return;
  announced = message;
  announcements += 1;
  if (saveState.value === "error") notify.error(message);
  else notify.warning(message);
};
watch([saveState, saveMessage], ([state]) => {
  if (state === "saved" || state === "idle") announced = "";
  else if (state === "blocked" || state === "error") sayUnsaved();
});

// Back to the blank page. `loading` unmounts every section, so each one mounts afresh against the next
// request rather than keeping what the last one seeded into it.
const resetPage = () => {
  Object.assign(clientForm, blankClient());
  Object.assign(setupForm, { cseUserId: null, entityType: null, industry: null });
  request.value = null;
  workspace.value = null;
  engagementLive.value = null;
  workspaceDenied.value = false;
  additionalEntities.value = [];
  sendBacks.value = [];
  declinedReasons.value = [];
  attempted.value = false;
  errorMsg.value = "";
  loading.value = true;
};

// ---- A follow-up request ----
// Create COP on one of a client's other businesses opens this page, as a new request, naming the request
// and the row it came from. The row is read off that request so a reload comes back the same way, and its
// id goes with the create: the link is made by Save and Continue and by nothing before it, so backing out
// of the form leaves the row outstanding.
const followUp = computed(() => (isNew.value && route.query.from && route.query.entity
  ? { from: String(route.query.from), entity: String(route.query.entity) }
  : null));

const seedFollowUp = async () => {
  const source = followUp.value;
  if (!source) return;
  const [origin, ws] = await Promise.all([remsApi.get(source.from), remsApi.engagement(source.from)]);
  const row = (ws?.additionalEntities || []).find((r) => r.id === source.entity);
  if (!row) {
    notify.warning("That entity is no longer listed on the request it came from.");
    router.replace({ name: ROUTE_NEW });
    return;
  }
  // Somebody got there first, so it is not raised twice.
  if (row.createdRemsId) {
    notify.info(`${row.createdRemsNumber || "A request"} already exists for ${row.fullName}.`);
    router.replace({ name: ROUTE_VIEW, params: { id: row.createdRemsId } });
    return;
  }
  clientForm.type = origin?.type || "";
  // These rows are the client's other BUSINESSES, so the name is the legal name, whole.
  clientForm.clientName = row.fullName || "";
  clientForm.clientCorporateName = row.fullName || "";
  clientForm.customerEmail = row.emailAddress || "";
  clientForm.customerMobileNumber = row.phoneNumber || "";
};

// ---- Posting the client to Maconomy ----
// Standalone from the approval: the request page only reads the outcome. Sync now is on the Approvals list
// and the Maconomy settings page.
const dateFmt = useDateFormat();

const maconomySyncNote = computed(() => {
  const s = request.value?.maconomySync;
  if (!s) return "";
  const when = s.syncedOnUtc ? ` on ${dateFmt.formatDateTime(s.syncedOnUtc)}` : "";
  switch (s.status) {
    case "synced":
      return `Created in Maconomy${when}.`;
    case "linked":
      return s.syncedOnUtc
        ? `A Maconomy client with this client's email already existed; linked to it${when}.`
        : "This client is already a Maconomy client.";
    case "failed":
      return s.failureReason || "The last attempt failed.";
    case "pending":
      return "Queued for posting to Maconomy.";
    case "syncing":
      return "Posting to Maconomy now.";
    default:
      return s.syncEnabled
        ? "Not posted to Maconomy yet. Sync now is on the Approvals list and the Maconomy settings page."
        : "Not posted to Maconomy: the customer sync is switched off. Start it under Tenant Settings → Maconomy, then sync by hand.";
  }
});

// The engagement as a Maconomy job, read the same way.
const maconomyJobSyncNote = computed(() => {
  const s = request.value?.maconomyJobSync;
  if (!s) return "";
  const when = s.syncedOnUtc ? ` on ${dateFmt.formatDateTime(s.syncedOnUtc)}` : "";
  const who = s.syncedByName ? ` by ${s.syncedByName}` : "";
  switch (s.status) {
    case "synced":
      return `Created in Maconomy${when}${who}.`;
    case "failed":
      return s.failureReason || "The last attempt failed.";
    case "pending":
      return "Queued for posting to Maconomy as a job.";
    case "syncing":
      return "Posting the job to Maconomy now.";
    default:
      if (!s.syncEnabled) {
        return "No Maconomy engagement: the job sync is switched off. Start it under Tenant Settings → Maconomy → Job.";
      }
      return s.blockedReason ||
        "No Maconomy engagement yet. Sync job now is on the Approvals list, COP Review and the Maconomy settings page's Job tab.";
  }
});

const load = async () => {
  // Seeding writes to the very state the watchers above listen to, and that is the page catching up with
  // the server rather than the user typing.
  suspendSaves();
  try {
    // Nothing to read for a request that does not exist: the blank form IS the state — unless it was
    // opened from Create COP, which fills it in before the client section mounts and reads it.
    if (isNew.value) {
      try {
        await seedFollowUp();
      } catch (err) {
        notify.error(getApiErrorMessage(err));
      }
      loading.value = false;
      return;
    }
    loading.value = true;
    errorMsg.value = "";
    try {
      // A refused workspace is not a failed page: the request itself still reads, and the setup section
      // says why it is empty. Settled rather than awaited so one outcome cannot hide the other.
      const [detail, wsResult] = await Promise.all([
        remsApi.get(remsId.value),
        remsApi.engagement(remsId.value).then((ws) => ({ ws }), () => ({ denied: true }))
      ]);
      const ws = wsResult.ws || null;
      workspaceDenied.value = !!wsResult.denied;
      request.value = detail;
      workspace.value = ws;
      engagementLive.value = ws?.engagement || null;
      seedForms(detail, ws);
      sendBacks.value = await remsApi.sendBacks(remsId.value).catch(() => []);
      additionalEntities.value = ws?.additionalEntities || [];
      declinedReasons.value = await loadDeclineReasons(ws?.engagement?.id);
    } catch (err) {
      errorMsg.value = getApiErrorMessage(err);
    } finally {
      loading.value = false;
    }
    // The form is for working the request. A reader with nothing to work on it — a stale link, or the
    // move they just made having handed it on — gets the page that reads it instead.
    if (route.name === ROUTE_EDIT && request.value && !canManage.value) {
      notify.info("Nothing on this request is yours to work right now, so it opened read-only.");
      router.replace({ name: ROUTE_VIEW, params: { id: remsId.value } });
    }
  } finally {
    clientBaseline = clientSnapshot();
    // A tick, so the sections re-rendering off the freshly seeded state settles before edits count again.
    await nextTick();
    resetSaves();
    resumeSaves();
    // Whatever was picked before the request existed is writable against it now.
    if (pendingSetupPick) {
      if (pendingSetupPick.entityType || pendingSetupPick.cseUserId) markDirty("form");
      if (pendingSetupPick.industry) markDirty("industry");
      pendingSetupPick = null;
    }
  }
};

// One request per page, but the page outlives the id: creating one replaces "new" with its id, and the
// Create-COP action on another of the client's businesses moves it to a new request entirely. The route
// changes but the component is reused, so what the last request left on screen is cleared by hand.
watch(remsId, (id) => {
  if (!id) resetPage();
  load();
});

// Leaving a tab commits what was typed on it rather than waiting out the debounce, and arriving at
// Approval re-reads the engagement so the round reflects the setup that was just saved.
watch(tab, async (name) => {
  await flushSaves();
  if (name === "approval") await refreshEngagement();
});

// The read-only page, from the form's header. Leaving commits the debounce (onBeforeRouteLeave), so this
// is a plain link.
const viewRoute = computed(() => ({ name: ROUTE_VIEW, params: { id: remsId.value } }));

// ---- The one save: filing the draft ----
// A request has to exist before anything else on this page can be written against it, so the client section is
// committed by hand.
const createDraft = async () => {
  attempted.value = true;
  const problem = createProblem();
  if (problem) {
    notify.warning(problem);
    return;
  }

  saving.value = true;
  // The create writes the client row only.
  pendingSetupPick = {
    cseUserId: setupForm.cseUserId,
    entityType: setupForm.entityType,
    industry: setupForm.industry
  };
  // Held outside the try: once the request exists, this page is about THAT request whatever fails
  // afterwards, or a second attempt would file a second copy of it.
  let created = null;
  try {
    // The row Create COP was pressed on goes with the create, so the originating request stops flagging
    // it — linked by this one write and by nothing before it.
    created = await remsApi.create({ ...clientPayload(), fromAdditionalEntityId: followUp.value?.entity });
    const mediaIds = (await clientFieldsRef.value?.uploadAttachments(created.id)) || [];
    if (mediaIds.length) await remsApi.addFiles(created.id, mediaIds);
    notify.success(`${created.remsNumber} saved as a draft. Everything from here saves itself.`);
  } catch (err) {
    const detail = getApiErrorMessage(err);
    // A failure after the request itself was written is not "nothing happened", and saying so would send
    // the user back to a form they think is unsaved.
    notify.error(created
      ? `${created.remsNumber} was created, but its attachments did not save: ${detail}`
      : detail);
  } finally {
    saving.value = false;
    // Leaves the URL on the request that now exists, open for editing, on the tab that comes next.
    if (created) {
      router.replace({ name: ROUTE_EDIT, params: { id: created.id }, query: { tab: "setup" } });
    } else {
      // Nothing was created, so nothing reloads and the picks are still on screen where they were made.
      pendingSetupPick = null;
    }
  }
};

// Takes one already-saved attachment off the request.
const removeAttachment = async (file, done) => {
  try {
    const ok = await confirm({
      title: "Remove attachment",
      message: `Take "${file.fileName || "this file"}" off this request? It stops being part of what the ` +
        "approvers see. This does not delete the file itself.",
      confirmLabel: "Remove",
      type: "danger"
    });
    if (!ok) return;
    request.value = await remsApi.removeFile(remsId.value, file.id);
    notify.success("Attachment removed.");
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    done?.();
  }
};

// ---- Workflow moves ----
// Each of these hands the request to somebody else, so whatever is still sitting in the debounce goes with
// it.
const openSend = async () => {
  const said = announcements;
  await flushSaves();
  // Still pending after a flush means refused, or not fillable yet. Either way it is said, not sent.
  if (savePending.value) {
    if (announcements === said) sayUnsaved(true);
    return;
  }
  sendOpen.value = true;
};

// The hand-off to the admins for a client whose intake is on file. No form goes out. Confirmed because it
// is the initiator's last move on the request.
const submitForReview = async () => {
  const said = announcements;
  await flushSaves();
  if (savePending.value) {
    if (announcements === said) sayUnsaved(true);
    return;
  }
  const number = request.value?.remsNumber || "This request";
  const client = request.value?.clientName || "The client";
  const onFile = intakeOnFile.value;
  const since = onFile?.submittedOnUtc ? ` since ${dateFmt.formatDateTime(onFile.submittedOnUtc)}` : "";
  const via = onFile?.remsNumber ? ` (${onFile.remsNumber})` : "";
  const why = intakeNotNeeded.value
    ? `${client} is an existing Maconomy customer, so no intake form is needed`
    : `${client}'s intake is on file${since}${via}`;
  const ok = await confirm({
    title: "Submit for review",
    message: `${why}. ${number} moves to COP Review for somebody else to ` +
      "pick up; no form is sent to the client. Continue?",
    confirmLabel: "Submit for review"
  });
  if (!ok) return;
  acting.value = true;
  try {
    await remsApi.submitForReview(remsId.value);
    notify.success(`${number} is now on COP Review, waiting to be picked up.`);
    await load();
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    acting.value = false;
  }
};

// A new request from this one's setup. Its tax card starts blank: a copy is another return, with a year end
// and a form of its own, so it opens on the setup tab where that is filled.
const copying = ref(false);
const copyRequest = async () => {
  await flushSaves();
  const ok = await confirm({
    title: "Copy this request",
    message: `A new draft for ${request.value?.clientName || "the same client"} with this engagement setup ` +
      "carried over — team, fees, marketing tags, commission and files. Its fiscal year end and due dates " +
      "start blank. Continue?",
    confirmLabel: "Copy"
  });
  if (!ok) return;
  copying.value = true;
  try {
    const copy = await remsApi.copy(remsId.value);
    notify.success(`${copy.remsNumber} created from ${request.value?.remsNumber}.`);
    router.push({ name: ROUTE_EDIT, params: { id: copy.id }, query: { tab: "setup" } });
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    copying.value = false;
  }
};

const openCopiedFrom = () => {
  if (request.value?.copiedFrom) router.push({ name: ROUTE_VIEW, params: { id: request.value.copiedFrom.id } });
};

const openReminder = async () => {
  await flushSaves();
  reminderOpen.value = true;
};

// `payload` is { reason, returnTo } off the dialog — returnTo names which of the two people on the request
// is being asked to do the work.
const sendBack = async (payload) => {
  acting.value = true;
  try {
    await flushSaves();
    await remsApi.sendBack(remsId.value, payload);
    const to = payload.returnTo === "cse"
      ? (request.value?.cse?.name || "the CSE")
      : (request.value?.audit?.createdBy || "the initiator");
    notify.success(`Sent back to ${to}. It stays on COP Review as returned.`);
    await load();
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    acting.value = false;
    sendBackOpen.value = false;
  }
};

const returnToAdmin = async () => {
  // Confirmed because it is the initiator's last move on the request: the setup goes read-only to them
  // the moment it lands with the reviewer, and getting it back means asking for another send-back.
  const admin = request.value?.assignedAdmin?.name || "the reviewer";
  const wasDeclined = status.value === REMS_STATUS.CHANGES_REQUESTED;
  const ok = await confirm({
    title: "Return to reviewer",
    message: `This hands the revised engagement setup to ${admin} to confirm, and notifies them. ` +
      "The setup is read-only to you until they act on it." +
      (wasDeclined ? " The request moves from Approvals back to COP Review." : "") + " Continue?",
    confirmLabel: "Return to reviewer"
  });
  if (!ok) return;
  acting.value = true;
  try {
    await flushSaves();
    await remsApi.returnToAdmin(remsId.value);
    notify.success("Returned to the reviewer for confirmation. It is on COP Review.");
    await load();
  } catch (err) {
    notify.error(getApiErrorMessage(err));
  } finally {
    acting.value = false;
  }
};

// Create COP on one of the client's other businesses: opens a new request pre-filled from what the client
// said about it (see seedFollowUp). Nothing is written here.
const createFollowUp = async (row) => {
  await flushSaves();
  router.push({ name: ROUTE_NEW, query: { from: remsId.value, entity: row.id } });
};

// Navigating away commits the debounce; closing the tab cannot be awaited, so that one is a warning.
onBeforeRouteLeave(async () => { await flushSaves(); });

const warnOnUnload = (e) => {
  if (!savePending.value) return;
  e.preventDefault();
  e.returnValue = "";
};

onMounted(async () => {
  window.addEventListener("beforeunload", warnOnUnload);
  await Promise.all([loadTypes(), loadEntityTypes(), loadEngagementOptions(), loadPickers()]);
  await load();
});

onBeforeUnmount(() => window.removeEventListener("beforeunload", warnOnUnload));
</script>

<style scoped>
.rf-card {
  border-radius: 12px;
}

/* ── The two panes ────────────────────────────────────────────────────────────────────────────────
   With a submission to show this is a flex row: the submitted form on a flex-basis the reader drags, the
   referral form taking whatever is left. WITHOUT one — a new request, a draft, anything the client has
   not answered yet — it is an ordinary block and the form has the page, exactly as it did before the
   pane existed.
   The flex declarations belong to --split for that reason. Left on the wrapper unconditionally, a lone
   pane is a flex item at its initial `flex: 0 1 auto`, which sizes it to its CONTENT rather than to the
   row: the form came out about 60% wide on /rems/requests/new and narrower still on a short tab. */
.rf-work {
  min-width: 0;
}
.rf-work--split {
  display: flex;
  align-items: flex-start;
}
.rf-work__pane {
  min-width: 0;   /* without it a wide table inside a pane sets the pane's width and the drag does nothing */
}
/* flex-basis is set inline from the split percentage; growing is the other pane's job. */
.rf-work--split .rf-work__pane { flex: 0 0 auto; }
.rf-work--split .rf-work__pane--main { flex: 1 1 0; }

.rf-work__gutter {
  flex: 0 0 12px;
  align-self: stretch;
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: col-resize;
  /* The hit area is twelve pixels; the line drawn inside it is two. A four-pixel target is a target
     people miss. */
  touch-action: none;
}
.rf-work__grip {
  width: 2px;
  height: 44px;
  border-radius: 2px;
  background: var(--line);
  transition: background 0.15s, height 0.15s;
}
.rf-work__gutter:hover .rf-work__grip,
.rf-work__gutter:focus-visible .rf-work__grip {
  background: var(--q-primary);
  height: 72px;
}
.rf-work__gutter:focus-visible {
  outline: 2px solid var(--teal-500);
  outline-offset: -2px;
  border-radius: 6px;
}

/* As tall as what the client sent, and the page scrolls as one: a scroll of its own hid the bottom of a
   long form, and a sticky pane taller than the screen never shows its end. */
.rf-submitted__head {
  display: flex;
  align-items: flex-start;
  padding: 12px 14px;
}
.rf-submitted__body {
  padding: 14px;
}

/* Under a laptop there is no width to split: two panes of a 1024px page leave the left one too narrow to
   read an address in and the right one too narrow to lay a form out in. They stack instead, the client's
   answers first — they are what the rest is filled in against. */
@media (max-width: 1023px) {
  .rf-work--split {
    flex-direction: column;
    align-items: stretch;
  }
  /* `auto` basis, !important, because the inline flex-basis from the drag would otherwise set the
     HEIGHT of the stacked pane. */
  .rf-work--split .rf-work__pane { flex: 1 1 auto !important; }
  .rf-work__gutter { display: none; }
  .rf-submitted {
    margin-bottom: 16px;
  }
}
/* ── The sections (the read-only page) ───────────────────────────────────────────────────────────
   One card each, stacked in the order the request is filled in. */
.rf-work__pane--main {
  display: flex;
  flex-direction: column;
  gap: 16px;
}
.rf-section__head {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 12px 16px;
}
.rf-section__title {
  font-size: 15px;
  font-weight: 600;
  color: var(--q-primary);
}
.rf-section__body {
  padding: 16px;
}

/* ── The tab strip (the form) ─────────────────────────────────────────────────────────────────── */
.rf-tabs {
  padding: 0 4px;
  /* col gives flex-basis 0; without this the strip cannot shrink past its tabs and its own overflow
     arrows never appear — it just pushes the note off the card instead. */
  min-width: 0;
}
.rf-tabbar {
  display: flex;
  flex-wrap: nowrap;
  align-items: center;
}

/* The right corner of the strip: the note about the tabs, and the step through them.
   flex-shrink 0 so the tabs give up their width first and fall back to their own overflow arrows. */
.rf-tabs__end {
  display: flex;
  align-items: center;
  gap: 8px;
  flex: 0 0 auto;
  padding: 6px 12px 6px 8px;
}

/* On a phone there is no width to share: three dense buttons and a five-tab strip on one line leaves
   neither readable. The actions take their own line under the tabs instead. */
@media (max-width: 599px) {
  .rf-tabbar { flex-wrap: wrap; }
  .rf-tabs { flex: 1 1 100%; }
  .rf-tabs__end {
    width: 100%;
    justify-content: flex-end;
    flex-wrap: wrap;
    border-top: 1px solid var(--line);
    padding: 8px 12px;
  }
}
/* A cursor that says "hover me": the icon carries the whole message and nothing about an icon otherwise
   suggests there is more behind it. */
.rf-tabs__note { cursor: help; }

/* The Maconomy line under the client details: chip, note and the Sync now button on one row, wrapping on a
   phone. */
.rf-maconomy-sync {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 10px;
}

/* min-width:0 is what lets this shrink inside the header's action group; without it the box refuses to go
   below the width of everything in it and nothing ever wraps. */
.rf-head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: flex-end;
  gap: 8px;
  min-width: 0;
}

/* The save indicator. It reports; it does not act — so it takes the header's STATUS size rather than its
   button size, and comes out a dot rather than a square that would sit among the buttons looking like
   one more of them. Round, because it carries an icon and no words: the badges beside it are pills for
   the same reason, and neither is the rounded rectangle a button is. Both numbers are inherited down the
   header bar, so this stays in step with them without repeating either here. */
.rf-save {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: var(--dh-status-height, 24px);
  height: var(--dh-status-height, 24px);
  border-radius: 50%;
}
.rf-save--idle { border: 1px solid var(--line); color: var(--ink-500); }
.rf-save--busy { background: var(--teal-050); color: var(--teal-900); }
.rf-save--ok { background: #e8f5ec; color: #1b5e34; }
.rf-save--warn { background: #fff4e5; color: #8a5300; }
.rf-save--bad { background: #fdecea; color: #8a1c12; }

.rf-alert {
  border-radius: 10px;
}
.rf-alert--warn { background: #fff4e5; color: #8a5300; }
.rf-alert--reject { background: #fdecea; color: #8a1c12; }
.rf-alert--lock { background: var(--teal-050); color: var(--teal-900); }

/* A phone spends the panel gutter on the fields instead, and the header actions line up with the
   breadcrumb above them once they have a line of their own. */
@media (max-width: 599px) {
  .rf-section__body,
  .rf-card :deep(.q-tab-panel) {
    padding: 12px 10px;
  }
  .rf-head {
    justify-content: flex-start;
  }
}

</style>

<style>
/* Unscoped, because it is set on <body>: while the divider is being dragged the pointer travels over
   text, and without this every pass selects a paragraph and the cursor keeps flicking back to an I-beam. */
body.rf-dragging {
  cursor: col-resize;
  user-select: none;
}
</style>
