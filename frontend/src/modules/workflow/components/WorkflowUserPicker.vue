<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { DirectoryOption } from './workflow-directory'
import { computed, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XCombobox } from '~/components'
import { toast } from '~/composables'
import { resolveUsers, searchUsers, toUserOption } from './workflow-directory'

/**
 * 审批人选人：远程检索当前上下文可见的启用用户，值为用户主键字符串（与受理人标识同形）
 *
 * 已选用户先按主键回显，再与检索结果合并，换一批候选时已选项仍念得出名字
 */
defineOptions({ name: 'WorkflowUserPicker', inheritAttrs: false })

const props = withDefaults(defineProps<{
  value?: string | string[] | null
  multiple?: boolean
  placeholder?: string
  invalid?: boolean
}>(), {
  value: null,
  multiple: false,
  placeholder: undefined,
  invalid: undefined,
})

const emit = defineEmits<{
  'update:value': [value: string | string[] | null]
}>()

const { t } = useI18n()

/** 已选用户的选项，换一批候选也不丢 */
const selectedOptions = ref<DirectoryOption[]>([])
/** 最近一次检索到的候选 */
const searchOptions = ref<DirectoryOption[]>([])
const loading = ref(false)
// 连着输入时只认最后一次检索
let seq = 0

const selectedIds = computed(() => {
  if (props.value === null || props.value === undefined)
    return []
  return Array.isArray(props.value)
    ? props.value
    : [props.value]
})

/** 下拉里的选项：已选的在前、候选在后，按用户主键去重 */
const options = computed(() => {
  const merged = new Map<string, DirectoryOption>()
  for (const option of [
    ...selectedOptions.value,
    ...searchOptions.value,
  ])
    merged.set(option.value, option)
  return [
    ...merged.values(),
  ]
})

/** 取用户失败的提示，检索候选与回显已选共用 */
function reportFailure(error: unknown) {
  toast.danger((error as Error)?.message || t('common.messages.load_failed'))
}

/** 把已选用户的名字补齐；取不到就提示，已选的照旧留着 */
async function syncSelected() {
  const missing = selectedIds.value.filter(id => !selectedOptions.value.some(option => option.value === id))
  // 都念得出名字了，不用再取
  if (missing.length === 0)
    return
  try {
    const users = await resolveUsers(selectedIds.value)
    selectedOptions.value = users.map(toUserOption)
  }
  catch (error) {
    reportFailure(error)
  }
}

/** 按关键字换一批候选，空关键字即取最前的一批；检索失败只提示，候选留着上一批 */
async function onSearch(keyword: string) {
  const searched = ++seq
  loading.value = true
  try {
    const users = await searchUsers(keyword)
    // 期间又输入了别的关键字，这次的结果作废
    if (searched === seq)
      searchOptions.value = users.map(toUserOption)
  }
  catch (error) {
    // 作废的那次出错也不提示
    if (searched === seq)
      reportFailure(error)
  }
  finally {
    if (searched === seq)
      loading.value = false
  }
}

/** 选择变化后按单选或多选的形态交回，一个都没选时交 null */
function onUpdate(value: string | number | Array<string | number> | null) {
  if (props.multiple) {
    const list = Array.isArray(value)
      ? value.map(item => String(item))
      : []
    emit('update:value', list.length > 0
      ? list
      : null)
    return
  }
  emit('update:value', value === null || value === undefined || Array.isArray(value)
    ? null
    : String(value))
}

// 外面换了已选用户（如打开另一条规则）时补名字
watch(selectedIds, () => {
  void syncSelected()
})

// 挂载时回显已选的，并先备好一批候选
onMounted(() => {
  void syncSelected()
  void onSearch('')
})
</script>

<template>
  <XCombobox
    v-bind="$attrs"
    :value="multiple ? selectedIds : (selectedIds[0] ?? null)"
    :options="options"
    :multiple="multiple"
    :loading="loading"
    :placeholder="placeholder"
    :invalid="invalid"
    clearable
    remote
    @search="onSearch"
    @update:value="onUpdate"
  />
</template>
