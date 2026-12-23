<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type { FieldArrayValueChangeDetails } from '@xihan-ui/headless'
import type { HttpCallForm, HttpCallMethod, HttpHeaderRow } from '../job'
import { XhFieldArrayAddTrigger, XhFieldArrayColumnHeader, XhFieldArrayHeader, XhFieldArrayItem, XhFieldArrayItemAction, XhFieldArrayItemCell, XhFieldArrayItemDeleteTrigger, XhFieldArrayItemLabel, XhFieldArrayRoot, XhFieldArrayTable, XhFieldBoundary, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhSwitch } from '@xihan-ui/vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { Icon, XFieldLabel, XInput, XJsonInput, XNumberInput, XSelect } from '~/components'
import { HTTP_CALL_MAX_HEADERS, HTTP_CALL_MAX_TIMEOUT, HTTP_CALL_METHODS, httpCallBodyIsJson, httpCallHasBody } from '../job'

/**
 * HTTP 调用作业的参数：地址、方法、等响应的秒数、请求头（逐行，可标为密钥）与请求体
 *
 * 新建作业选了 HTTP 调用类型时代替参数 JSON，放在父表单的两列网格里；请求头是字段数组的表格，
 * 字段的标签接到表格上，格里的控件用字段边界断开、各取列名；
 * 标为密钥的请求头由后端加密存储、之后不再回显，GET 与 HEAD 不显示请求体，请求体按 JSON 发时用 JSON 编辑器
 */
defineOptions({ name: 'HttpCallFields' })

defineProps<{
  /** 地址的提交前校验文案；没报出为空 */
  urlError?: string
  /** 请求头的提交前校验文案；没报出为空 */
  headersError?: string
  /** 请求体的校验文案；没报出为空 */
  bodyError?: string
}>()

const emit = defineEmits<{
  /** 焦点离开请求体，由父表单报出它的问题 */
  bodyLeave: []
}>()

const model = defineModel<HttpCallForm>({ required: true })

/** 请求体与地址的示例（与语言无关，不进文案；花括号也会被 vue-i18n 当成插值） */
const BODY_EXAMPLE = '{ "event": "daily" }'
const URL_EXAMPLE = 'https://example.com/hooks/daily'

const { t } = useI18n()
const methodOptions = HTTP_CALL_METHODS.map(method => ({ label: method, value: method }))
const headerColumns = computed(() => [
  {
    id: 'name',
    label: t('maintenance.jobs.http.header_name'),
    width: '2fr',
    minWidth: 120,
  },
  {
    id: 'value',
    label: t('maintenance.jobs.http.header_value'),
    width: '3fr',
    minWidth: 160,
  },
  {
    id: 'secret',
    label: t('maintenance.jobs.http.header_secret'),
    width: 'max-content',
  },
])

/** 改一个字段，换成一份新的交给父表单 */
function set<K extends keyof HttpCallForm>(field: K, value: HttpCallForm[K]) {
  model.value = { ...model.value, [field]: value }
}

/** 换请求方法，不认得的值不收 */
function onMethod(value: unknown) {
  const method = HTTP_CALL_METHODS.find(m => m === value)
  if (method)
    set('method', method as HttpCallMethod)
}

/** 改一行请求头，其余行不动 */
function setRow(index: number, patch: Partial<HttpHeaderRow>) {
  set('headers', model.value.headers.map((row, i) => i === index
    ? {
        ...row,
        ...patch,
      }
    : row))
}

/** 字段数组的行值原样取自受控的 headers */
function header(value: unknown): HttpHeaderRow {
  return value as HttpHeaderRow
}

/** 新增一行时的空请求头 */
function blankRow(): HttpHeaderRow {
  return { name: '', value: '', secret: false }
}

/** 请求头的行增减后整组写回 */
function onRows(details: FieldArrayValueChangeDetails) {
  set('headers', details.value as HttpHeaderRow[])
}
</script>

<template>
  <XhFieldRoot class="xh-span-2" :invalid="!!urlError" required>
    <XFieldLabel :help="t('maintenance.jobs.http.url_hint')">
      {{ t('maintenance.jobs.http.url') }}
    </XFieldLabel>
    <XhFieldControl>
      <XInput :value="model.url" name="httpUrl" clearable autocomplete="off" :placeholder="URL_EXAMPLE" @update:value="(value: string) => set('url', value)" />
    </XhFieldControl>
    <XhFieldErrorText>{{ urlError }}</XhFieldErrorText>
  </XhFieldRoot>

  <XhFieldRoot>
    <XhFieldLabel>{{ t('maintenance.jobs.http.method') }}</XhFieldLabel>
    <XhFieldControl>
      <XSelect :value="model.method" name="httpMethod" :options="methodOptions" @update:value="onMethod" />
    </XhFieldControl>
  </XhFieldRoot>

  <XhFieldRoot>
    <XFieldLabel :help="t('maintenance.jobs.http.timeout_hint')">
      {{ t('maintenance.jobs.http.timeout') }}
    </XFieldLabel>
    <XhFieldControl>
      <XNumberInput :value="model.timeoutSeconds" name="httpTimeoutSeconds" :min="1" :max="HTTP_CALL_MAX_TIMEOUT" :precision="0" :placeholder="t('maintenance.jobs.http.timeout_placeholder')" @update:value="(value: number | null) => set('timeoutSeconds', value)" />
    </XhFieldControl>
  </XhFieldRoot>

  <XhFieldRoot class="xh-span-2" :invalid="!!headersError">
    <XFieldLabel :help="t('maintenance.jobs.http.headers_hint')">
      {{ t('maintenance.jobs.http.headers') }}
    </XFieldLabel>
    <XhFieldArrayRoot
      v-slot="{ items }"
      layout="table"
      class="http-headers"
      data-testid="http-call-headers"
      :columns="headerColumns"
      :value="model.headers"
      :create-item="blankRow"
      :max-items="HTTP_CALL_MAX_HEADERS"
      :invalid="!!headersError"
      :translations="{ addTrigger: t('maintenance.jobs.http.header_add') }"
      @value-change="onRows"
    >
      <XhFieldArrayTable v-if="items.length > 0">
        <XhFieldArrayHeader>
          <XhFieldArrayColumnHeader v-for="column in headerColumns" :key="column.id" :value="column.id" />
        </XhFieldArrayHeader>
        <XhFieldArrayItem v-for="row in items" :key="row.key" :index="row.index">
          <XhFieldArrayItemLabel>{{ row.index + 1 }}</XhFieldArrayItemLabel>
          <XhFieldArrayItemCell value="name">
            <XhFieldBoundary>
              <XInput :value="header(row.value).name" autocomplete="off" placeholder="Authorization" :aria-label="t('maintenance.jobs.http.header_name')" @update:value="(value: string) => setRow(row.index, { name: value })" />
            </XhFieldBoundary>
          </XhFieldArrayItemCell>
          <XhFieldArrayItemCell value="value">
            <XhFieldBoundary>
              <XInput :value="header(row.value).value" :type="header(row.value).secret ? 'password' : 'text'" autocomplete="off" :aria-label="t('maintenance.jobs.http.header_value')" @update:value="(value: string) => setRow(row.index, { value })" />
            </XhFieldBoundary>
          </XhFieldArrayItemCell>
          <XhFieldArrayItemCell value="secret">
            <XhFieldBoundary>
              <XhSwitch :checked="header(row.value).secret" :aria-label="t('maintenance.jobs.http.header_secret')" @update:checked="(value: boolean) => setRow(row.index, { secret: value })" />
            </XhFieldBoundary>
          </XhFieldArrayItemCell>
          <XhFieldArrayItemAction>
            <XhFieldArrayItemDeleteTrigger />
          </XhFieldArrayItemAction>
        </XhFieldArrayItem>
      </XhFieldArrayTable>
      <XhFieldArrayAddTrigger>
        <Icon icon="lucide:plus" width="16" />
        {{ t('maintenance.jobs.http.header_add') }}
      </XhFieldArrayAddTrigger>
    </XhFieldArrayRoot>
    <XhFieldErrorText>{{ headersError }}</XhFieldErrorText>
  </XhFieldRoot>

  <XhFieldRoot v-if="httpCallHasBody(model.method)" class="xh-span-2" :invalid="!!bodyError" @focusout="emit('bodyLeave')">
    <XFieldLabel :help="t('maintenance.jobs.http.body_hint')">
      {{ t('maintenance.jobs.http.body') }}
    </XFieldLabel>
    <XhFieldControl>
      <XJsonInput v-if="httpCallBodyIsJson(model)" :value="model.body" name="httpBody" :placeholder="BODY_EXAMPLE" @update:value="(value: string) => set('body', value)" />
      <XInput v-else :value="model.body" name="httpBody" type="textarea" :autosize="{ minRows: 4, maxRows: 12 }" @update:value="(value: string) => set('body', value)" />
    </XhFieldControl>
    <XhFieldErrorText>{{ bodyError }}</XhFieldErrorText>
  </XhFieldRoot>
</template>

<style scoped>
.http-headers {
  inline-size: 100%;
}
</style>
