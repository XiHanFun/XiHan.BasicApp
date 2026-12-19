<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { TabsNode } from '@xihan-ui/headless'
import { useFieldControl, XhButton, XhInputGroupRoot, XhRadioGroupItem, XhRadioGroupItemText, XhRadioGroupRoot, XhSwitch, XhTabsRoot, XhToggleGroupItem, XhToggleGroupRoot } from '@xihan-ui/vue'
import { computed, nextTick, onBeforeUnmount, reactive, ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon } from '~/iconify'
import XEditModal from './XEditModal.vue'
import XInput from './XInput.vue'
import XNumberInput from './XNumberInput.vue'
import XSelect from './XSelect.vue'

/**
 * Cron 表达式编辑组件（公共组件）
 *
 * - 表现为「输入框 + 构建器按钮」，点击按钮弹出可视化构建器（不直接占用表单空间）
 * - 支持 5 段（分 时 日 月 周）与 6 段（秒 分 时 日 月 周），与后端 CronHelper 方言一致
 * - 字段语法：* ? , - /（不含 L/W/#）；周 0-6（0=周日）
 * - v-model:value 双向绑定表达式字符串；构建器与手动输入实时同步，并预览最近执行时间
 */
defineOptions({ name: 'CronExpression' })

const props = withDefaults(defineProps<{
  /** 表达式（v-model） */
  value?: string | null
  /** 新建（空值）时默认是否包含秒（6 段） */
  secondsDefault?: boolean
  /** 预览的执行次数 */
  previewCount?: number
  /** 输入框占位符 */
  placeholder?: string
}>(), {
  secondsDefault: true,
  previewCount: 5,
})

const emit = defineEmits<{ 'update:value': [string] }>()

const { t } = useI18n()

// 外层字段写了 :as-child="false"（根是 div，标签的 for 指不到），接线由这里落到真正的输入框上
const fieldControl = useFieldControl()
const secondsLabelId = useId()

type FieldKey = 'second' | 'minute' | 'hour' | 'day' | 'month' | 'week'
type FieldMode = 'every' | 'interval' | 'range' | 'specific' | 'unspecified'

interface FieldState {
  mode: FieldMode
  start: number
  step: number
  from: number
  to: number
  values: number[]
}

interface FieldDef {
  key: FieldKey
  label: string
  min: number
  max: number
  unspecified: boolean
}

const builderVisible = ref(false)
const hasSeconds = ref(props.secondsDefault)
const rawText = ref(props.value ?? '')

const weekNames = computed(() => t('component.cron.week_names').split(','))

const fieldDefs = computed<FieldDef[]>(() => [
  {
    key: 'second',
    label: t('component.cron.field_second'),
    min: 0,
    max: 59,
    unspecified: false,
  },
  {
    key: 'minute',
    label: t('component.cron.field_minute'),
    min: 0,
    max: 59,
    unspecified: false,
  },
  {
    key: 'hour',
    label: t('component.cron.field_hour'),
    min: 0,
    max: 23,
    unspecified: false,
  },
  {
    key: 'day',
    label: t('component.cron.field_day'),
    min: 1,
    max: 31,
    unspecified: true,
  },
  {
    key: 'month',
    label: t('component.cron.field_month'),
    min: 1,
    max: 12,
    unspecified: false,
  },
  {
    key: 'week',
    label: t('component.cron.field_week'),
    min: 0,
    max: 6,
    unspecified: true,
  },
])

const activeFieldDefs = computed(() =>
  hasSeconds.value
    ? fieldDefs.value
    : fieldDefs.value.filter(d => d.key !== 'second'))

/** 按键取字段定义，找不到时退回分 */
function defOf(key: FieldKey): FieldDef {
  return fieldDefs.value.find(d => d.key === key) ?? fieldDefs.value[1]!
}

/** 一个字段的初始状态：不限，各输入框停在该字段的最小值 */
function createField(min: number): FieldState {
  return {
    mode: 'every',
    start: min,
    step: 1,
    from: min,
    to: min,
    values: [],
  }
}

const fields = reactive<Record<FieldKey, FieldState>>({
  second: createField(0),
  minute: createField(0),
  hour: createField(0),
  day: createField(1),
  month: createField(1),
  week: createField(0),
})
const tabCollection = computed<TabsNode[]>(() =>
  activeFieldDefs.value.map(def => ({ value: def.key, label: def.label })),
)

const activeTab = ref<FieldKey>('minute')

// 防止「解析回填」触发「再次 emit」造成回环
let syncingFromValue = false

// ── 工具 ───────────────────────────────────────────────────────
const MONTH_NAMES = [
  'JAN',
  'FEB',
  'MAR',
  'APR',
  'MAY',
  'JUN',
  'JUL',
  'AUG',
  'SEP',
  'OCT',
  'NOV',
  'DEC',
]
const DAY_NAMES = [
  'SUN',
  'MON',
  'TUE',
  'WED',
  'THU',
  'FRI',
  'SAT',
]

/** 夹到范围内；输入框清空产生的 NaN 按最小值算 */
function clamp(v: number, min: number, max: number): number {
  return Math.min(max, Math.max(min, Number.isFinite(v)
    ? v
    : min))
}

/** 段里的一个值转成数字：认数字，也认月份、星期的英文缩写；都不是就用回退值 */
function toNum(v: string, def: FieldDef, fallback: number): number {
  const n = Number.parseInt(v, 10)
  if (!Number.isNaN(n)) {
    return n
  }
  const u = v.trim().toUpperCase()
  // 上限 12 的字段是月份，JAN 为 1
  if (def.max === 12) {
    const mi = MONTH_NAMES.indexOf(u)
    if (mi >= 0) {
      return mi + 1
    }
  }
  // 上限 6 的字段是星期，SUN 为 0
  if (def.max === 6) {
    const di = DAY_NAMES.indexOf(u)
    if (di >= 0) {
      return di
    }
  }
  return fallback
}

// ── 字段 ↔ 字符串 ──────────────────────────────────────────────

/** 字段状态 → 表达式里的那一段；「指定值」一个都没选时写成 *，等同不限 */
function fieldToStr(f: FieldState, def: FieldDef): string {
  switch (f.mode) {
    case 'every':
      return '*'
    case 'unspecified':
      return '?'
    case 'interval':
      return `${clamp(f.start, def.min, def.max)}/${Math.max(1, f.step)}`
    case 'range':
      return `${clamp(f.from, def.min, def.max)}-${clamp(f.to, def.min, def.max)}`
    case 'specific':
      return f.values.length
        ? [...f.values].sort((a, b) => a - b).join(',')
        : '*'
    default:
      return '*'
  }
}

/** 表达式里的一段 → 字段状态；认不出的值按该字段的最小值算 */
function parseFieldStr(raw: string, def: FieldDef): FieldState {
  const f = createField(def.min)
  const s = (raw ?? '').trim()
  if (s === '' || s === '*') {
    f.mode = 'every'
    return f
  }
  // 问号只有日和周能写，出现在别的字段就当作不限
  if (s === '?') {
    f.mode = def.unspecified ? 'unspecified' : 'every'
    return f
  }
  // 起点/步长：起点写 * 或没写就从最小值起
  if (s.includes('/')) {
    const segs = s.split('/')
    const head = segs[0] ?? '*'
    f.mode = 'interval'
    f.start = head === '*' || head === ''
      ? def.min
      : toNum(head, def, def.min)
    f.step = Math.max(1, Number.parseInt(segs[1] ?? '1', 10) || 1)
    return f
  }
  // 整段就是一个数字区间
  if (/^\d+-\d+$/.test(s)) {
    const segs = s.split('-')
    f.mode = 'range'
    f.from = toNum(segs[0] ?? '', def, def.min)
    f.to = toNum(segs[1] ?? '', def, def.max)
    return f
  }
  // 列表（含名称、内嵌区间）
  const values: number[] = []
  for (const part of s.split(',')) {
    const p = part.trim()
    const rng = p.match(/^(\d+)-(\d+)$/)
    if (rng) {
      const a = toNum(rng[1] ?? '', def, def.min)
      const b = toNum(rng[2] ?? '', def, def.max)
      for (let i = a; i <= b; i++) {
        values.push(i)
      }
    }
    else if (p) {
      values.push(toNum(p, def, def.min))
    }
  }
  // 去重、丢掉越界的值再排序
  f.mode = 'specific'
  f.values = [
    ...new Set(values),
  ].filter(v => v >= def.min && v <= def.max).sort((a, b) => a - b)
  return f
}

// ── 组装 / 解析整表达式 ────────────────────────────────────────
const fieldOrder = computed<FieldKey[]>(() =>
  hasSeconds.value
    ? [
        'second',
        'minute',
        'hour',
        'day',
        'month',
        'week',
      ]
    : [
        'minute',
        'hour',
        'day',
        'month',
        'week',
      ])

const expression = computed(() => fieldOrder.value.map(k => fieldToStr(fields[k], defOf(k))).join(' '))

/** 把表达式拆开回填到构建器；不是 5 段或 6 段就不动 */
function applyExpression(raw: string | null | undefined): void {
  const parts = (raw ?? '').trim().split(/\s+/).filter(Boolean)
  if (parts.length !== 5 && parts.length !== 6) {
    return
  }
  // 回填引起的变化不往外发：先立标志，等这一轮监听跑完再放开
  syncingFromValue = true
  // 先定有没有秒，下面按段落顺序对应的字段才不会错位
  hasSeconds.value = parts.length === 6
  fieldOrder.value.forEach((k, i) => {
    Object.assign(fields[k], parseFieldStr(parts[i] ?? '*', defOf(k)))
  })
  void nextTick(() => {
    syncingFromValue = false
  })
}

// 构建器结构变化 → 向上 emit（同步回填期间不发）
watch([
  () => hasSeconds.value,
  fields,
], () => {
  if (syncingFromValue) {
    return
  }
  rawText.value = expression.value
  emit('update:value', expression.value)
}, { deep: true })

// 外部值变化 → 同步输入框与构建器
watch(() => props.value, (v) => {
  rawText.value = v ?? ''
  if ((v ?? '').trim() && (v ?? '') !== expression.value) {
    applyExpression(v)
  }
}, { immediate: true })

// 关掉秒时正停在秒的页签，就挪到分，免得停在不存在的页签上
watch(hasSeconds, () => {
  if (activeTab.value === 'second' && !hasSeconds.value) {
    activeTab.value = 'minute'
  }
})

// ── 输入框（手动编辑）────────────────────────────────────────────

/** 手动输入的提交：能解析就回填构建器，原样上抛（段数不对由 isValid 标红） */
function applyRaw(): void {
  const v = rawText.value.trim()
  applyExpression(v)
  emit('update:value', v)
}

const isValid = computed(() => {
  const len = rawText.value.trim().split(/\s+/).filter(Boolean).length
  return len === 0 || len === 5 || len === 6
})

// ── 指定值选项 ─────────────────────────────────────────────────

/** 「指定值」下拉的选项：星期给名称，其余列出范围内的每个数 */
function specificOptions(def: FieldDef): { label: string, value: number }[] {
  if (def.key === 'week') {
    return weekNames.value.map((n, i) => ({ label: n, value: i }))
  }
  const out: { label: string, value: number }[] = []
  for (let i = def.min; i <= def.max; i++) {
    out.push({
      label: String(i),
      value: i,
    })
  }
  return out
}

// ── 预览：最近 N 次执行（各段都命中才算；周 0-6=周日..周六）──
function fieldAllowed(f: FieldState, def: FieldDef): Set<number> | null {
  switch (f.mode) {
    case 'every':
    case 'unspecified':
      return null // 任意
    case 'interval': {
      const set = new Set<number>()
      for (let i = clamp(f.start, def.min, def.max); i <= def.max; i += Math.max(1, f.step)) {
        set.add(i)
      }
      return set
    }
    case 'range': {
      const set = new Set<number>()
      for (let i = clamp(f.from, def.min, def.max); i <= clamp(f.to, def.min, def.max); i++) {
        set.add(i)
      }
      return set
    }
    case 'specific':
      // 未选值时视为通配（与 fieldToStr 输出 '*' 一致），避免空集导致永不匹配的长循环
      return f.values.length
        ? new Set(f.values)
        : null
    default:
      return null
  }
}

const nextRuns = ref<Date[]>([])
let previewTimer: ReturnType<typeof setTimeout> | null = null

/**
 * 计算最近 N 次执行
 * 任一字段为空集即永不匹配，直接返回，避免空转
 * 按分钟推进、命中后再扫秒（同后端），避免 6 段逐秒数千万次循环
 */
function computeNextRuns(): Date[] {
  const sec = hasSeconds.value
    ? fieldAllowed(fields.second, defOf('second'))
    : new Set([0])
  const min = fieldAllowed(fields.minute, defOf('minute'))
  const hour = fieldAllowed(fields.hour, defOf('hour'))
  const day = fieldAllowed(fields.day, defOf('day'))
  const month = fieldAllowed(fields.month, defOf('month'))
  const week = fieldAllowed(fields.week, defOf('week'))
  if ([sec, min, hour, day, month, week].some(s => s !== null && s.size === 0)) {
    return []
  }
  const hit = (set: Set<number> | null, v: number): boolean => set === null || set.has(v)

  const results: Date[] = []
  const now = new Date()
  const cursor = new Date(now.getFullYear(), now.getMonth(), now.getDate(), now.getHours(), now.getMinutes(), 0, 0)
  const startSecond = now.getSeconds() + 1
  const maxMinutes = 366 * 24 * 60 * 5 // 最多查约 5 年的分钟（防死循环）
  for (let m = 0; m < maxMinutes && results.length < props.previewCount; m++) {
    if (
      hit(month, cursor.getMonth() + 1)
      && hit(day, cursor.getDate())
      && hit(week, cursor.getDay())
      && hit(hour, cursor.getHours())
      && hit(min, cursor.getMinutes())
    ) {
      const fromSec = m === 0
        ? startSecond
        : 0
      for (let s = fromSec; s <= 59 && results.length < props.previewCount; s++) {
        if (hit(sec, s)) {
          results.push(new Date(cursor.getFullYear(), cursor.getMonth(), cursor.getDate(), cursor.getHours(), cursor.getMinutes(), s))
        }
      }
    }
    cursor.setMinutes(cursor.getMinutes() + 1)
  }
  return results
}

// 预览防抖：仅弹窗打开时计算，并合并快速连续修改，避免点击切换时卡顿
watch([builderVisible, expression], () => {
  if (previewTimer) {
    clearTimeout(previewTimer)
    previewTimer = null
  }
  if (!builderVisible.value) {
    nextRuns.value = []
    return
  }
  previewTimer = setTimeout(() => {
    nextRuns.value = computeNextRuns()
  }, 200)
}, { immediate: true })

// 撤掉还没到点的预览计算
onBeforeUnmount(() => {
  if (previewTimer) {
    clearTimeout(previewTimer)
  }
})

/** 预览时间按本地时区显示到秒 */
function fmt(d: Date): string {
  const p = (n: number): string => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}:${p(d.getSeconds())}`
}

// ── 预设 ───────────────────────────────────────────────────────
const presets = computed(() => [
  {
    label: t('component.cron.preset_per_minute'),
    value: '0 * * * * ?',
  },
  {
    label: t('component.cron.preset_per_5min'),
    value: '0 0/5 * * * ?',
  },
  {
    label: t('component.cron.preset_hourly'),
    value: '0 0 * * * ?',
  },
  {
    label: t('component.cron.preset_daily'),
    value: '0 0 0 * * ?',
  },
  {
    label: t('component.cron.preset_weekly'),
    value: '0 0 0 ? * 1',
  },
  {
    label: t('component.cron.preset_monthly'),
    value: '0 0 0 1 * ?',
  },
])
/** 与当前表达式相同的那个预设（关掉秒时按去掉秒段比）；手工改过字段就没有一个匹配 */
const activePreset = computed(() => presets.value.find(p => p.value === expression.value || p.value.split(' ').slice(1).join(' ') === expression.value)?.value ?? null)

/** 套用预设：回填构建器并上抛表达式 */
function applyPreset(v: string): void {
  applyExpression(v)
  emit('update:value', v)
}

/** 切换按钮组不许清空：再点当前预设不会发 null，这里只接新值 */
function onPresetChange(v: string | null): void {
  if (v && v !== activePreset.value)
    applyPreset(v)
}
</script>

<template>
  <div class="cron-field">
    <!-- 输入框与「构建」钮拼成组件库的输入组：同一行、两者贴合，描边与焦点环由组的外轮廓画，中缝不留描边 -->
    <XhInputGroupRoot class="cron-input-group">
      <XInput
        v-bind="fieldControl"
        v-model:value="rawText"
        :invalid="!isValid"
        :placeholder="placeholder ?? '* * * * * ?'"
        @blur="applyRaw"
        @enter="applyRaw"
      />
      <XhButton variant="subtle" size="sm" tone="brand" @click="builderVisible = true">
        <Icon icon="lucide:wand-2" />
        {{ t('component.cron.build') }}
      </XhButton>
    </XhInputGroupRoot>

    <XEditModal
      v-model:show="builderVisible"
      :title="t('component.cron.title')"
      :width="600"
      :save-text="t('component.cron.done')"
      @save="builderVisible = false"
    >
      <div class="cron-editor">
        <!-- 预设 + 秒开关 -->
        <div class="cron-toolbar">
          <!-- 预设是切换按钮组：与当前表达式相同的那个高亮，点别的即套用；手工改过字段就没有高亮 -->
          <XhToggleGroupRoot
            size="sm"
            class="cron-presets"
            :value="activePreset"
            :allow-empty="false"
            :aria-label="t('component.cron.presets_label')"
            @update:value="onPresetChange"
          >
            <XhToggleGroupItem v-for="p in presets" :key="p.value" :value="p.value">
              {{ p.label }}
            </XhToggleGroupItem>
          </XhToggleGroupRoot>
          <label class="cron-seconds">
            <span :id="secondsLabelId">{{ t('component.cron.with_seconds') }}</span>
            <XhSwitch v-model:checked="hasSeconds" size="sm" :aria-labelledby="secondsLabelId" />
          </label>
        </div>

        <!-- 字段编辑：标签由 collection 铺开，面板内容按当前字段渲染 -->
        <XhTabsRoot
          v-model:value="activeTab"
          :collection="tabCollection"
          variant="line"
          size="sm"
        >
          <template #panel="node">
            <!-- 单选组根接管冒泡上来的方向键（移焦并改选）；行内的数字框与下拉都在它的子树里，
                 各自 @keydown.stop 把按键留在自己身上，否则按 ↑ 会切走模式、←/→ 挪不动光标 -->
            <XhRadioGroupRoot
              v-if="defOf(node.value as FieldKey)"
              v-model:value="fields[node.value as FieldKey].mode"
              class="cron-modes"
            >
              <div class="cron-mode-row">
                <XhRadioGroupItem value="every">
                  <XhRadioGroupItemText>
                    {{ t('component.cron.mode_every', { unit: defOf(node.value as FieldKey).label }) }}
                  </XhRadioGroupItemText>
                </XhRadioGroupItem>
              </div>
              <div class="cron-mode-row">
                <XhRadioGroupItem value="interval">
                  <XhRadioGroupItemText>{{ t('component.cron.mode_interval') }}</XhRadioGroupItemText>
                </XhRadioGroupItem>
                <span class="cron-inline" :class="{ 'is-disabled': fields[node.value as FieldKey].mode !== 'interval' }" @keydown.stop>
                  {{ t('component.cron.from') }}
                  <XNumberInput
                    v-model:value="fields[node.value as FieldKey].start"
                    size="sm"
                    :show-button="false"
                    :min="defOf(node.value as FieldKey).min"
                    :max="defOf(node.value as FieldKey).max"
                    :disabled="fields[node.value as FieldKey].mode !== 'interval'"
                    class="w-22"
                  />
                  {{ t('component.cron.every_step') }}
                  <XNumberInput
                    v-model:value="fields[node.value as FieldKey].step"
                    size="sm"
                    :show-button="false"
                    :min="1"
                    :max="defOf(node.value as FieldKey).max"
                    :disabled="fields[node.value as FieldKey].mode !== 'interval'"
                    class="w-22"
                  />
                  {{ defOf(node.value as FieldKey).label }}
                </span>
              </div>
              <div class="cron-mode-row">
                <XhRadioGroupItem value="range">
                  <XhRadioGroupItemText>{{ t('component.cron.mode_range') }}</XhRadioGroupItemText>
                </XhRadioGroupItem>
                <span class="cron-inline" :class="{ 'is-disabled': fields[node.value as FieldKey].mode !== 'range' }" @keydown.stop>
                  {{ t('component.cron.from') }}
                  <XNumberInput
                    v-model:value="fields[node.value as FieldKey].from"
                    size="sm"
                    :show-button="false"
                    :min="defOf(node.value as FieldKey).min"
                    :max="defOf(node.value as FieldKey).max"
                    :disabled="fields[node.value as FieldKey].mode !== 'range'"
                    class="w-22"
                  />
                  {{ t('component.cron.to') }}
                  <XNumberInput
                    v-model:value="fields[node.value as FieldKey].to"
                    size="sm"
                    :show-button="false"
                    :min="defOf(node.value as FieldKey).min"
                    :max="defOf(node.value as FieldKey).max"
                    :disabled="fields[node.value as FieldKey].mode !== 'range'"
                    class="w-22"
                  />
                </span>
              </div>
              <div class="cron-mode-row">
                <XhRadioGroupItem value="specific">
                  <XhRadioGroupItemText>{{ t('component.cron.mode_specific') }}</XhRadioGroupItemText>
                </XhRadioGroupItem>
                <XSelect
                  v-model:value="fields[node.value as FieldKey].values"
                  class="cron-specific"
                  multiple
                  size="sm"
                  :options="specificOptions(defOf(node.value as FieldKey))"
                  :max-tag-count="6"
                  :placeholder="t('component.cron.specific_placeholder', { unit: defOf(node.value as FieldKey).label })"
                  :disabled="fields[node.value as FieldKey].mode !== 'specific'"
                  @keydown.stop
                />
              </div>
              <div v-if="defOf(node.value as FieldKey).unspecified" class="cron-mode-row">
                <XhRadioGroupItem value="unspecified">
                  <XhRadioGroupItemText>{{ t('component.cron.mode_unspecified') }}</XhRadioGroupItemText>
                </XhRadioGroupItem>
              </div>
            </XhRadioGroupRoot>
          </template>
        </XhTabsRoot>

        <!-- 预览 -->
        <div class="cron-preview">
          <div class="cron-preview-title">
            {{ t('component.cron.preview', { count: previewCount }) }}
          </div>
          <ul v-if="nextRuns.length" class="cron-preview-list">
            <li v-for="(d, i) in nextRuns" :key="i">
              {{ fmt(d) }}
            </li>
          </ul>
          <div v-else class="cron-preview-empty">
            {{ t('component.cron.preview_none') }}
          </div>
        </div>
      </div>

      <template #footer-extra>
        <code class="cron-footer-expr">{{ expression }}</code>
      </template>
    </XEditModal>
  </div>
</template>

<style scoped>
.cron-field {
  width: 100%;
}

/* 输入组铺满字段格；组是 inline-flex，输入框占满余下的宽、钮不缩 */
.cron-input-group {
  inline-size: 100%;
}

.cron-input-group > :first-child {
  flex: 1 1 auto;
  min-inline-size: 0;
}

.cron-input-group > :last-child {
  flex: none;
}

.cron-editor {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2_5);
}

.cron-toolbar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--xh-space-3);
}

.cron-seconds {
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-1_5);
  flex-shrink: 0;
  font-size: var(--xh-font-size-sm);
  color: var(--xh-fg-muted);
}

.cron-modes {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2);
  padding: var(--xh-space-1) var(--xh-space-0_5);
}

.cron-mode-row {
  display: flex;
  align-items: center;
  gap: var(--xh-space-2);
  min-height: var(--xh-control-h-sm);
  flex-wrap: wrap;
}

.cron-inline {
  display: inline-flex;
  align-items: center;
  gap: var(--xh-space-1_5);
  font-size: var(--xh-font-size-sm);
  color: var(--xh-fg-default);
  transition: opacity var(--xh-motion-duration-micro) var(--xh-motion-ease-enter);
}

.cron-inline.is-disabled {
  opacity: 0.45;
}

.cron-specific {
  flex: 1;
  min-width: calc(var(--xh-space-8) * 7);
  max-width: calc(var(--xh-space-8) * 13);
}

.cron-preview {
  border-radius: var(--xh-shape-control);
  background: color-mix(in srgb, var(--xh-bg-subtle) 40%, transparent);
  padding: var(--xh-space-2) var(--xh-space-3);
}

.cron-preview-title {
  font-size: var(--xh-font-size-xs);
  font-weight: 600;
  color: var(--xh-fg-muted);
  margin-bottom: var(--xh-space-1);
}

.cron-preview-list {
  margin: 0;
  padding: 0;
  list-style: none;
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(calc(var(--xh-space-8) * 5.25), 1fr));
  gap: var(--xh-space-0_5) var(--xh-space-4);
}

.cron-preview-list li {
  font-size: var(--xh-font-size-xs);
  font-family: var(--xh-font-family-mono);
  color: var(--xh-fg-default);
}

.cron-preview-empty {
  font-size: var(--xh-font-size-xs);
  color: var(--xh-fg-muted);
}

.cron-footer {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--xh-space-3);
}

.cron-footer-expr {
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-sm);
  color: var(--xh-fg-brand);
}
</style>
