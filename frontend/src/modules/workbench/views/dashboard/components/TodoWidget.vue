<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import { XhButton, XhCheckbox } from '@xihan-ui/vue'
import { computed, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XInput } from '~/components'
import { Icon } from '~/iconify'
import WidgetCard from './WidgetCard.vue'

/**
 * 便签待办小组件：随手记的待办清单
 *
 * 只存在本机浏览器的 localStorage，不同步到服务端，换设备看不到
 */
defineOptions({ name: 'TodoWidget' })

interface Todo {
  id: number
  text: string
  done: boolean
}

const STORAGE_KEY = 'xh:workbench:todos'
const { t } = useI18n()
const todos = ref<Todo[]>([])
const draft = ref('')

// 读出本机存的待办，没存过或内容坏了就从空清单开始
onMounted(() => {
  try {
    const raw = localStorage.getItem(STORAGE_KEY)
    todos.value = raw
      ? (JSON.parse(raw) as Todo[])
      : []
  }
  catch {
    todos.value = []
  }
})

// 增删、打勾都随即存回本机
watch(todos, value => localStorage.setItem(STORAGE_KEY, JSON.stringify(value)), { deep: true })

const hasDone = computed(() => todos.value.some(item => item.done))

/** 把输入框里的内容加到清单最前面 */
function add() {
  const text = draft.value.trim()
  // 没写字不加
  if (!text)
    return
  todos.value.unshift({
    id: Date.now(),
    text,
    done: false,
  })
  draft.value = ''
}
/** 删掉一条 */
function remove(id: number) {
  todos.value = todos.value.filter(item => item.id !== id)
}
/** 清掉已打勾的 */
function clearDone() {
  todos.value = todos.value.filter(item => !item.done)
}
</script>

<template>
  <WidgetCard icon="lucide:check-square" :title="t('workbench.widgets.todo.title')">
    <template #extra>
      <XhButton v-if="hasDone" size="sm" variant="ghost" @click="clearDone">
        {{ t('workbench.widgets.todo_clear_done') }}
      </XhButton>
    </template>
    <div class="flex h-full flex-col gap-2">
      <XInput v-model:value="draft" size="sm" clearable :placeholder="t('workbench.widgets.todo_placeholder')" @enter="add" />
      <div v-if="!todos.length" class="flex flex-1 items-center justify-center text-sm text-muted-foreground">
        {{ t('workbench.widgets.todo_empty') }}
      </div>
      <div v-else class="flex min-h-0 flex-1 flex-col gap-0.5 overflow-auto">
        <div
          v-for="item in todos"
          :key="item.id"
          class="group flex items-center gap-2 rounded px-1 py-1 transition-colors hover:bg-muted"
        >
          <!-- 文字要截断与划线，不放进复选框的标签插槽，读屏名直接给 -->
          <XhCheckbox v-model:checked="item.done" :aria-label="item.text" />
          <span class="min-w-0 flex-1 truncate text-sm" :class="item.done ? 'text-muted-foreground line-through' : 'text-foreground'">{{ item.text }}</span>
          <!-- 悬停这一行或键盘聚焦才露出：显隐落在外层，不在组件库按钮的根上写过渡 -->
          <span class="shrink-0 opacity-0 transition-opacity group-hover:opacity-100 focus-within:opacity-100">
            <XhButton variant="ghost" size="sm" icon-only class="x-icon-btn" :aria-label="t('workbench.widgets.todo_delete')" @click="remove(item.id)">
              <Icon icon="lucide:x" />
            </XhButton>
          </span>
        </div>
      </div>
    </div>
  </WidgetCard>
</template>
