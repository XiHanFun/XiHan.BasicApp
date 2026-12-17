<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useSequence } from '~/composables'
import { Icon } from '~/iconify'
import { useDemoSteps, WelcomeDemoChip, WelcomeDemoScene } from '../kit'

/**
 * 欢迎页演示：表单设计器。物料拖进表单；校验与联动点选即配；切到预览按三档宽度试填
 */
defineOptions({ name: 'WelcomeDesignerFormDemo' })

type Kind = 'date' | 'input' | 'select' | 'signature' | 'table' | 'upload'

const PALETTE: { kind: Kind, icon: string }[] = [
  { kind: 'input', icon: 'lucide:text-cursor-input' },
  { kind: 'select', icon: 'lucide:list' },
  { kind: 'date', icon: 'lucide:calendar' },
  { kind: 'upload', icon: 'lucide:upload' },
  { kind: 'signature', icon: 'lucide:signature' },
  { kind: 'table', icon: 'lucide:table' },
]
const WIDTHS = [
  { name: 'desktop', icon: 'lucide:monitor', size: 100 },
  { name: 'tablet', icon: 'lucide:tablet', size: 68 },
  { name: 'phone', icon: 'lucide:smartphone', size: 40 },
]

const steps = useDemoSteps('designers', ['form_fields', 'form_rules', 'form_preview'])
const phase = ref(0)
const added = ref(0)
/** 第二幕：选了「另一种」之后，依赖它的字段出现；必填字段没填时报错 */
const branch = ref(false)
const invalid = ref(false)
const width = ref(0)

const loop = useSequence(async (wait) => {
  phase.value = 0
  added.value = 0
  branch.value = false
  invalid.value = false
  width.value = 0
  await wait(400)
  for (let n = 1; n <= PALETTE.length; n++) {
    added.value = n
    await wait(520)
  }
  await wait(800)
  phase.value = 1
  await wait(700)
  branch.value = true
  await wait(1200)
  invalid.value = true
  await wait(1300)
  invalid.value = false
  branch.value = false
  await wait(500)
  phase.value = 2
  for (let n = 0; n < WIDTHS.length; n++) {
    width.value = n
    await wait(1300)
  }
  await wait(400)
})

onMounted(loop.start)
</script>

<template>
  <WelcomeDemoScene :steps="steps" :phase="phase">
    <div class="fd">
      <aside class="fd__palette" :class="{ 'is-hidden': phase === 2 }">
        <span
          v-for="(item, n) in PALETTE"
          :key="item.kind"
          class="fd__tool"
          :class="{ 'is-on': phase === 0 && n === added - 1 }"
        >
          <Icon :icon="item.icon" />
        </span>
      </aside>
      <div class="fd__stage">
        <div class="fd__devices" :class="{ 'is-shown': phase === 2 }">
          <WelcomeDemoChip
            v-for="(item, n) in WIDTHS"
            :key="item.name"
            :icon="item.icon"
            :label="item.name"
            mono
            tone="warning"
            :state="n === width ? 'on' : 'idle'"
          />
        </div>
        <div class="fd__form" :style="{ '--form-width': `${phase === 2 ? WIDTHS[width]!.size : 100}%` }" :class="{ 'is-narrow': phase === 2 && width === 2 }">
          <div v-for="(item, n) in PALETTE" :key="item.kind" class="fd__field" :class="[`is-${item.kind}`, { 'is-added': n < added }]">
            <span class="fd__label" />
            <span class="fd__control" :class="{ 'is-invalid': invalid && item.kind === 'input' }">
              <Icon v-if="item.kind !== 'input'" :icon="item.icon" />
            </span>
          </div>
          <div class="fd__field is-extra" :class="{ 'is-added': branch }">
            <span class="fd__label" />
            <span class="fd__control" />
          </div>
        </div>
        <div class="fd__rules" :class="{ 'is-shown': phase === 1 }">
          <WelcomeDemoChip icon="lucide:eye" label="visible when type = 'other'" mono tone="info" :state="branch ? 'on' : 'idle'" />
          <WelcomeDemoChip icon="lucide:asterisk" label="required · /^\d{11}$/" mono tone="danger" :state="invalid ? 'on' : 'idle'" />
        </div>
      </div>
    </div>
  </WelcomeDemoScene>
</template>

<style scoped>
.fd {
  display: flex;
  gap: var(--xh-space-3);
  block-size: 100%;
}

.fd__palette {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1_5);
  padding: var(--xh-space-2);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-surface-raised);
  transition:
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    margin var(--xh-motion-duration-move) var(--xh-motion-ease-enter);
}

.fd__palette.is-hidden {
  margin-inline-start: calc(var(--xh-space-8) * -1.6);
  opacity: 0;
}

.fd__tool {
  display: grid;
  place-items: center;
  inline-size: var(--xh-space-7);
  block-size: var(--xh-space-7);
  border-radius: var(--xh-shape-inset);
  color: var(--xh-fg-muted);
  transition:
    color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter),
    background-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.fd__tool.is-on {
  background-color: color-mix(in oklab, var(--xh-fg-warning) 18%, transparent);
  color: var(--xh-fg-warning);
}

.fd__stage {
  display: flex;
  flex: 1;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-2);
  min-inline-size: 0;
}

.fd__devices,
.fd__rules {
  display: flex;
  gap: var(--xh-space-1_5);
  max-block-size: 0;
  overflow: hidden;
  opacity: 0;
  transition:
    max-block-size var(--xh-motion-duration-move) var(--xh-motion-ease-enter),
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.fd__devices.is-shown,
.fd__rules.is-shown {
  max-block-size: var(--xh-space-8);
  opacity: 1;
}

.fd__form {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: var(--xh-space-2) var(--xh-space-3);
  inline-size: var(--form-width);
  padding: var(--xh-space-3);
  border: 1px solid var(--xh-border-default);
  border-radius: var(--xh-shape-surface);
  background-color: var(--xh-bg-surface-raised);
  box-shadow: var(--xh-shadow-sm);
  transition: inline-size var(--xh-motion-duration-reveal) var(--xh-motion-ease-enter-strong);
}

.fd__form.is-narrow {
  grid-template-columns: minmax(0, 1fr);
}

.fd__field {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1);
  max-block-size: 0;
  overflow: hidden;
  opacity: 0;
  transition:
    max-block-size var(--xh-motion-duration-move) var(--xh-motion-ease-enter),
    opacity var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.fd__field.is-added {
  max-block-size: calc(var(--xh-space-8) * 2);
  opacity: 1;
}

.fd__field.is-table,
.fd__field.is-upload,
.fd__field.is-extra {
  grid-column: 1 / -1;
}

.fd__label {
  inline-size: 36%;
  block-size: var(--xh-space-1);
  border-radius: var(--xh-shape-pill);
  background-color: var(--xh-bg-subtle-active);
}

.fd__control {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  block-size: var(--xh-space-5);
  padding-inline: var(--xh-space-1_5);
  border: 1px solid var(--xh-border-strong);
  border-radius: var(--xh-shape-control);
  color: var(--xh-fg-subtle);
  transition: border-color var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.fd__control.is-invalid {
  border-color: var(--xh-fg-danger);
  box-shadow: 0 0 0 2px color-mix(in oklab, var(--xh-fg-danger) 20%, transparent);
}

.fd__field.is-upload .fd__control {
  justify-content: center;
  block-size: var(--xh-space-7);
  border-style: dashed;
}

.fd__field.is-table .fd__control {
  justify-content: center;
  block-size: var(--xh-space-7);
  background-image: linear-gradient(var(--xh-border-default) 1px, transparent 1px);
  background-size: 100% var(--xh-space-2_5);
}

.fd__field.is-extra .fd__control {
  border-color: var(--xh-fg-info);
  background-color: color-mix(in oklab, var(--xh-fg-info) 8%, transparent);
}
</style>
