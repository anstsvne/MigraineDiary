<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref } from 'vue'

import DiaryIcon from '@/components/diary/DiaryIcon.vue'
import VitalMeasurementCreateView from '@/views/VitalMeasurementCreateView.vue'
import VitalMeasurementEditView from '@/views/VitalMeasurementEditView.vue'

const props = withDefaults(
  defineProps<{
    mode?: 'create' | 'edit'
    measurementId?: string | null
    initialAttackId?: string | null
  }>(),
  { mode: 'create', measurementId: null, initialAttackId: null },
)

const emit = defineEmits<{
  (event: 'saved'): void
  (event: 'closed'): void
}>()

const dialog = ref<HTMLDialogElement | null>(null)
const visible = ref(false)
const createForm = ref<InstanceType<typeof VitalMeasurementCreateView> | null>(null)
const editForm = ref<InstanceType<typeof VitalMeasurementEditView> | null>(null)

let opener: HTMLElement | null = null
let oldBodyOverflow = ''

function isSaving(): boolean {
  return Boolean(createForm.value?.isSaving() || editForm.value?.isSaving())
}

async function open(): Promise<void> {
  if (dialog.value?.open) return
  opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
  visible.value = true
  await nextTick()
  if (!dialog.value || dialog.value.open) return
  oldBodyOverflow = document.body.style.overflow
  dialog.value.showModal()
  document.body.style.overflow = 'hidden'
}

function close(): void {
  if (isSaving()) return
  dialog.value?.close()
}

function onCancel(event: Event): void {
  if (isSaving()) event.preventDefault()
}

function onClose(): void {
  visible.value = false
  document.body.style.overflow = oldBodyOverflow
  opener?.focus()
  opener = null
  emit('closed')
}

function onSaved(): void {
  // Save finished in the embedded form. Close the dialog, then refresh the list.
  dialog.value?.close()
  emit('saved')
}

function onBackdropClick(event: MouseEvent): void {
  const modal = dialog.value
  if (!modal || event.target !== modal) return
  const rect = modal.getBoundingClientRect()
  const inside =
    event.clientX >= rect.left &&
    event.clientX <= rect.right &&
    event.clientY >= rect.top &&
    event.clientY <= rect.bottom
  if (!inside) close()
}

onBeforeUnmount(() => {
  if (dialog.value?.open) dialog.value.close()
  document.body.style.overflow = oldBodyOverflow
})

defineExpose({ open, close })
</script>

<template>
  <dialog
    ref="dialog"
    class="vital-measurement-dialog"
    aria-labelledby="vital-dialog-title"
    @cancel="onCancel"
    @close="onClose"
    @click="onBackdropClick"
  >
    <header class="dialog-header">
      <button
        type="button"
        class="icon-button"
        :disabled="isSaving()"
        aria-label="Назад к истории измерений"
        title="Назад"
        @click="close"
      >
        <DiaryIcon name="left" :size="23" />
      </button>
      <h2 id="vital-dialog-title">
        {{ props.mode === 'edit' ? 'Редактировать измерение' : 'Новое измерение' }}
      </h2>
      <span aria-hidden="true"></span>
    </header>

    <div v-if="visible" class="dialog-content">
      <VitalMeasurementEditView
        v-if="props.mode === 'edit' && props.measurementId"
        :key="`edit:${props.measurementId}`"
        ref="editForm"
        embedded
        :embedded-measurement-id="props.measurementId"
        @saved="onSaved"
        @cancel="close"
      />
      <VitalMeasurementCreateView
        v-else-if="props.mode === 'create'"
        :key="`create:${props.initialAttackId ?? 'none'}`"
        ref="createForm"
        embedded
        :initial-attack-id="props.initialAttackId"
        @saved="onSaved"
        @cancel="close"
      />
      <p v-else role="alert" class="dialog-error">Не удалось определить измерение для редактирования.</p>
    </div>
  </dialog>
</template>

<style scoped>
.vital-measurement-dialog {
  box-sizing: border-box;
  width: min(820px, calc(100% - 32px));
  max-width: none;
  max-height: 92dvh;
  padding: 0;
  border: 1px solid var(--md-border, #e7d9f0);
  border-radius: 26px;
  overflow-x: hidden;
  overflow-y: auto;
  background: #fffafd;
  color: var(--md-dark, #352445);
  box-shadow: 0 16px 90px #301d4c55;
}

.vital-measurement-dialog::backdrop {
  background: #34204177;
}

.dialog-header {
  position: sticky;
  top: 0;
  z-index: 3;
  display: grid;
  grid-template-columns: 44px minmax(0, 1fr) 44px;
  align-items: center;
  gap: 8px;
  min-height: 74px;
  padding: 12px 20px;
  border-bottom: 1px solid var(--md-border, #e7d9f0);
  background: #fffafd;
}

.dialog-header h2 {
  min-width: 0;
  margin: 0;
  color: var(--md-dark, #352445);
  font-size: clamp(18px, 2.2vw, 24px);
  font-weight: 750;
  line-height: 1.3;
  text-align: center;
}

.icon-button {
  display: grid;
  place-items: center;
  width: 44px;
  height: 44px;
  padding: 0;
  border: 0;
  border-radius: 50%;
  color: var(--md-primary, #8051b7);
  background: transparent;
  cursor: pointer;
  transition: background-color 180ms ease;
}

.icon-button:hover:not(:disabled) {
  background: #f0e2fa;
}

.icon-button:disabled {
  opacity: 0.5;
}

.dialog-content :deep(.create-page),
.dialog-content :deep(.edit-page) {
  box-sizing: border-box;
  width: 100%;
  max-width: none;
  margin: 0;
  padding: 0;
  border: 0;
  border-radius: 0;
  overflow: visible;
  background: transparent;
  box-shadow: none;
}

.dialog-content :deep(.measurement-form) {
  padding: 4px 30px 28px;
}

.dialog-content :deep(.form-section:first-child) {
  padding-top: 20px;
}

.dialog-content :deep(.state-panel) {
  margin: 24px 30px;
}

.dialog-error {
  margin: 24px 30px;
  color: #b13756;
}

@media (max-width: 640px) {
  .vital-measurement-dialog {
    width: calc(100% - 16px);
    max-height: 95dvh;
    border-radius: 18px;
  }

  .dialog-header {
    min-height: 64px;
    padding: 10px 12px;
  }

  .dialog-content :deep(.measurement-form) {
    padding: 4px 18px 20px;
  }

  .dialog-content :deep(.state-panel) {
    margin: 18px;
  }
}

@media (prefers-reduced-motion: reduce) {
  .icon-button {
    transition: none;
  }
}
</style>
