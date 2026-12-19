<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script setup lang="ts">
import type {
  ChatDepartmentPickerNode,
} from '../types'
import type { SelectOption, TreeSelectOption } from '~/types'
import {
  XhButton,
  XhButtonIndicator,
  XhButtonLabel,
  XhDialogBody,
  XhDialogCloseTrigger,
  XhDialogContent,
  XhDialogFooter,
  XhDialogHeader,
  XhDialogRoot,
  XhDialogTitle,
  XhFieldControl,
  XhFieldErrorText,
  XhFieldLabel,
  XhFieldRoot,
} from '@xihan-ui/vue'
import { computed, ref, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import XInput from '~/components/common/XInput.vue'
import XSelect from '~/components/common/XSelect.vue'
import XTreeSelect from '~/components/common/XTreeSelect.vue'
import { toast, useFieldErrors } from '~/composables'
import { getChatAssistantProvider, useUserStore } from '~/stores'
import {
  getChatApi,
} from '../api-contract'
import { useChatStore } from '../store'
import {
  CHAT_MAX_GROUP_NAME_LENGTH,
} from '../types'
import { chatErrorText } from './chat-helpers'

import ChatMemberPicker from './ChatMemberPicker.vue'

export type ChatStartMode = 'assistant' | 'department' | 'group' | 'single'

/**
 * 发起聊天对话框：按方式发起单聊、建群、部门群或 AI 助手会话
 *
 * 方式由会话列表的「新建」菜单经聊天面板传入；每次打开都换一份新的选人状态
 */
defineOptions({ name: 'ChatStartDialog' })

const props = defineProps<{
  mode: ChatStartMode
}>()

const emit = defineEmits<{
  started: []
}>()

const show = defineModel<boolean>('show', { default: false })

const { t } = useI18n()
const chatStore = useChatStore()
const userStore = useUserStore()

const submitting = ref(false)
// 打开的次数：选人按它换一份新的
const pickerSession = ref(0)
const singleUserIds = ref<string[]>([])
const groupName = ref('')
const groupMemberIds = ref<string[]>([])
const departmentId = ref<null | string>(null)
const departmentOptions = ref<TreeSelectOption[]>([])
const departmentLoading = ref(false)
const assistantId = ref<null | string>(null)
const assistantOptions = ref<SelectOption[]>([])
const assistantLoading = ref(false)
/** 按发起方式查必填，报在对应字段下方；后端返回的错误用 toast */
const fieldsRoot = useTemplateRef<HTMLElement>('fieldsRoot')
const fieldErrors = useFieldErrors({
  validate: () => ({
    singleUser: props.mode === 'single' && !singleUserIds.value.length && t('chat.start.user_required'),
    groupName: props.mode === 'group' && !groupName.value.trim() && t('chat.start.group_name_required'),
    groupMembers: props.mode === 'group' && !groupMemberIds.value.length && t('chat.start.members_required'),
    department: props.mode === 'department' && !departmentId.value && t('chat.start.department_required'),
    assistant: props.mode === 'assistant' && !assistantId.value && t('chat.start.assistant_required'),
  }),
  root: fieldsRoot,
})

const title = computed(() => {
  switch (props.mode) {
    case 'single':
      return t('chat.start.single_title')
    case 'group':
      return t('chat.start.group_title')
    case 'assistant':
      return t('chat.start.assistant_title')
    default:
      return t('chat.start.department_title')
  }
})

const currentUserId = computed(() => userStore.userInfo?.basicId ?? '')

// 建群要并排放下候选与已选两栏，其余几种只有一栏或一个字段
const dialogWidthClass = computed(() => {
  switch (props.mode) {
    case 'group':
      return 'max-w-3xl'
    case 'single':
      return 'max-w-xl'
    default:
      return 'max-w-lg'
  }
})

/** 部门树节点换成树形下拉的选项，没有下级的不带 children */
function mapDepartment(node: ChatDepartmentPickerNode): TreeSelectOption {
  return {
    value: node.departmentId,
    label: node.departmentName,
    children: node.children?.length
      ? node.children.map(mapDepartment)
      : undefined,
  }
}

/** 取部门树；取到过就留着，之后打开不再请求 */
async function loadDepartments() {
  if (departmentOptions.value.length || departmentLoading.value) {
    return
  }
  departmentLoading.value = true
  try {
    const nodes = await getChatApi().departmentTree()
    departmentOptions.value = nodes.map(mapDepartment)
  }
  catch (error) {
    // 取不到就留空，下次打开再取
    departmentOptions.value = []
    toast.danger(chatErrorText(error) || t('common.messages.operation_failed'))
  }
  finally {
    departmentLoading.value = false
  }
}

/** 取可用的 AI 助手（每次打开都重取），并先选好一个 */
async function loadAssistants() {
  if (assistantLoading.value) {
    return
  }
  assistantLoading.value = true
  try {
    const items = await getChatAssistantProvider()!.availableAssistants()
    assistantOptions.value = items.map(item => ({
      value: item.id,
      label: item.name,
    }))
    // 优先选标为缺省的助手，没有就选第一个
    assistantId.value = items.find(item => item.isDefault)?.id ?? items[0]?.id ?? null
  }
  catch (error) {
    assistantOptions.value = []
    toast.danger(chatErrorText(error) || t('common.messages.operation_failed'))
  }
  finally {
    assistantLoading.value = false
  }
}

// 每次打开从空白开始：换一份新的选人状态，清掉上次填的与报错，再按方式取候选
watch(show, (visible) => {
  if (visible) {
    pickerSession.value++
    singleUserIds.value = []
    groupName.value = ''
    groupMemberIds.value = []
    departmentId.value = null
    assistantId.value = null
    fieldErrors.clear()
    if (props.mode === 'department') {
      void loadDepartments()
    }
    if (props.mode === 'assistant') {
      void loadAssistants()
    }
  }
})

/** 提交：必填齐了就按方式发起会话，成了收起对话框，失败留着可改 */
async function handleConfirm() {
  if (submitting.value || !fieldErrors.check()) {
    return
  }

  submitting.value = true
  try {
    if (props.mode === 'single') {
      await chatStore.startSingleConversation(singleUserIds.value[0]!)
    }
    else if (props.mode === 'group') {
      await chatStore.startGroupConversation(groupName.value.trim(), groupMemberIds.value)
    }
    else if (props.mode === 'assistant') {
      await chatStore.startAssistantConversation(assistantId.value!)
    }
    else {
      await chatStore.startDepartmentConversation(departmentId.value!)
    }
    show.value = false
    emit('started')
  }
  catch (error) {
    // 请求层不弹统一提示：后端的本地化正文由这里提示
    toast.danger(chatErrorText(error) || t('common.messages.operation_failed'))
  }
  finally {
    submitting.value = false
  }
}
</script>

<template>
  <XhDialogRoot v-model:open="show">
    <XhDialogContent :class="dialogWidthClass">
      <XhDialogHeader>
        <XhDialogTitle>{{ title }}</XhDialogTitle>
      </XhDialogHeader>
      <XhDialogCloseTrigger />
      <XhDialogBody>
        <div ref="fieldsRoot" class="flex flex-col gap-3">
          <template v-if="props.mode === 'single'">
            <!-- 选人随第一次打开才挂上，之后每次打开换一份新的：搜索、范围与已选不带到下一次；关着时留着，退场动画里正文不塌
                 选人是一组控件，不放进字段控件（那是给单个输入框的壳），名字经 aria-label 给到组上 -->
            <XhFieldRoot v-if="pickerSession > 0" :invalid="fieldErrors.invalid('singleUser')" required>
              <XhFieldLabel>{{ t('chat.start.user_label') }}</XhFieldLabel>
              <ChatMemberPicker
                :key="pickerSession"
                v-model:value="singleUserIds"
                :multiple="false"
                :exclude-user-ids="[currentUserId]"
                :aria-label="t('chat.start.user_label')"
              />
              <XhFieldErrorText>{{ fieldErrors.error('singleUser') }}</XhFieldErrorText>
            </XhFieldRoot>
          </template>

          <template v-else-if="props.mode === 'group'">
            <XhFieldRoot :invalid="fieldErrors.invalid('groupName')" required>
              <XhFieldLabel>{{ t('chat.start.group_name_label') }}</XhFieldLabel>
              <XhFieldControl>
                <XInput
                  v-model:value="groupName"
                  :max-length="CHAT_MAX_GROUP_NAME_LENGTH"
                  show-count
                  :placeholder="t('chat.start.group_name_placeholder')"
                />
              </XhFieldControl>
              <XhFieldErrorText>{{ fieldErrors.error('groupName') }}</XhFieldErrorText>
            </XhFieldRoot>
            <XhFieldRoot v-if="pickerSession > 0" :invalid="fieldErrors.invalid('groupMembers')" required>
              <XhFieldLabel>{{ t('chat.start.members_label') }}</XhFieldLabel>
              <ChatMemberPicker
                :key="pickerSession"
                v-model:value="groupMemberIds"
                :exclude-user-ids="[currentUserId]"
                :aria-label="t('chat.start.members_label')"
              />
              <XhFieldErrorText>{{ fieldErrors.error('groupMembers') }}</XhFieldErrorText>
            </XhFieldRoot>
          </template>

          <XhFieldRoot v-else-if="props.mode === 'assistant'" :invalid="fieldErrors.invalid('assistant')" required>
            <XhFieldLabel>{{ t('chat.start.assistant_label') }}</XhFieldLabel>
            <XhFieldControl>
              <XSelect
                v-model:value="assistantId"
                :options="assistantOptions"
                clearable
                :placeholder="t('chat.start.assistant_placeholder')"
              />
            </XhFieldControl>
            <XhFieldErrorText>{{ fieldErrors.error('assistant') }}</XhFieldErrorText>
          </XhFieldRoot>

          <XhFieldRoot v-else :invalid="fieldErrors.invalid('department')" required>
            <XhFieldLabel>{{ t('chat.start.department_label') }}</XhFieldLabel>
            <XhFieldControl>
              <XTreeSelect
                v-model:value="departmentId"
                :options="departmentOptions"
                :loading="departmentLoading"
                clearable
                :placeholder="t('chat.start.department_placeholder')"
              />
            </XhFieldControl>
            <XhFieldErrorText>{{ fieldErrors.error('department') }}</XhFieldErrorText>
          </XhFieldRoot>
        </div>
      </XhDialogBody>

      <XhDialogFooter>
        <XhButton variant="subtle" size="sm" :disabled="submitting" @click="show = false">
          {{ t('chat.start.cancel') }}
        </XhButton>
        <XhButton variant="subtle" size="sm" tone="brand" :loading="submitting" @click="handleConfirm">
          <XhButtonIndicator />
          <XhButtonLabel>{{ t('chat.start.confirm') }}</XhButtonLabel>
        </XhButton>
      </XhDialogFooter>
    </XhDialogContent>
  </XhDialogRoot>
</template>
