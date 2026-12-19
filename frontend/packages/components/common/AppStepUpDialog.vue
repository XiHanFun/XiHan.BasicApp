<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { StepUpMethod } from '~/contracts'
import { XhAlertContent, XhAlertDescription, XhAlertIndicator, XhAlertRoot, XhAlertTitle, XhButton, XhButtonIndicator, XhButtonLabel, XhFieldControl, XhFieldErrorText, XhFieldRoot, XhFormRoot, XhPinInputInput, XhPinInputRoot, XhTimerDisplay, XhTimerRoot } from '@xihan-ui/vue'
import { computed, ref, useId, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { settleStepUp, toast, useStepUpPrompt } from '~/composables'
import { auth as authApi } from '~/contracts'
import { Icon } from '~/iconify'
import { ApiError, ErrorCodes } from '~/request'
import { useAuthStore } from '~/stores'
import XEditModal from './XEditModal.vue'
import XFieldLabel from './XFieldLabel.vue'
import XInput from './XInput.vue'
import XSelect from './XSelect.vue'

/**
 * 二次验证框
 *
 * 敏感操作回 SECURITY_DENIED_007 时由请求层拉起（见 composables/step-up），整个应用只有这一个：
 * 取当前用户能用的方式（auth.step-up-methods），邮箱与短信先发码，认证器直接输码，密码直接输密码；验证通过即换上新会话、交回新令牌，原调用随之重放
 * 关掉即取消，原调用以那个错误结束；码错、密码错留在框里显示剩余次数，连错用完会话即失效，由请求层回登录页
 */
defineOptions({ name: 'AppStepUpDialog' })

const CODE_LENGTH = 6
/** 验证码的第一格（组件库的格子带 data-index） */
const FIRST_CELL_SELECTOR = '[data-scope="pin-input"][data-part="input"][data-index="0"]'

const { t } = useI18n()
const auth = useAuthStore()
const prompt = useStepUpPrompt()
const formId = useId()

const open = ref(false)
const loading = ref(false)
const verifying = ref(false)
const sending = ref(false)
const methods = ref<StepUpMethod[]>([])
const method = ref<null | StepUpMethod>(null)
const code = ref<string[]>([])
const password = ref('')
const passwordInput = useTemplateRef<InstanceType<typeof XInput>>('passwordInput')
const codeCells = useTemplateRef<HTMLElement>('codeCells')
const fieldError = ref<null | string>(null)
const resendSeconds = ref(0)

const description = computed(() => {
  const maxAge = prompt.value?.maxAge
  if (maxAge == null)
    return t('component.step_up.description')
  return maxAge % 60 === 0
    ? t('component.step_up.description_minutes', { minutes: maxAge / 60 })
    : t('component.step_up.description_seconds', { seconds: maxAge })
})

const methodOptions = computed(() => methods.value.map(value => ({
  label: methodLabel(value),
  value,
})))
const usesPassword = computed(() => method.value === 'Password')
const usesTotp = computed(() => method.value === 'Totp')
const sendsCode = computed(() => method.value === 'Email' || method.value === 'Phone')
const codeHelp = computed(() => method.value === 'Email'
  ? t('component.step_up.code_help_email')
  : method.value === 'Phone'
    ? t('component.step_up.code_help_phone')
    : t('component.step_up.code_help_totp'))
const codeText = computed(() => code.value.join(''))

/** 验证方式的显示名 */
function methodLabel(value: StepUpMethod): string {
  if (value === 'Password')
    return t('component.step_up.method_password')
  if (value === 'Email')
    return t('component.step_up.method_email')
  if (value === 'Phone')
    return t('component.step_up.method_phone')
  return t('component.step_up.method_totp')
}

/** 取出能显示的错误文字；抛出来的不是 Error 就转成字符串 */
function messageOf(error: unknown): string {
  return error instanceof Error
    ? error.message
    : String(error)
}

/** 回到刚弹出的状态：方式、输入、报错与重发倒计时都清掉 */
function reset() {
  methods.value = []
  method.value = null
  code.value = []
  password.value = ''
  fieldError.value = null
  resendSeconds.value = 0
}

/** 取当前用户能用的验证方式，并选好缺省的那个 */
async function load() {
  loading.value = true
  try {
    const result = await authApi.stepUpMethods({})
    methods.value = [...result.methods]
    // 后端给了预选方式就用它，没给就先停在第一种；一种都没有即为空
    method.value = result.method ?? result.methods[0] ?? null
  }
  catch (error) {
    toast.danger(messageOf(error) || t('component.step_up.load_failed'))
  }
  finally {
    loading.value = false
  }
}

// 有敏感操作等着验证就弹框、从头取方式；验证完或取消后等待者没了，框随之关上
watch(prompt, (next) => {
  open.value = next !== null
  if (next) {
    reset()
    void load()
  }
}, { immediate: true })

// 换了方式，上一种方式填的内容、报错与倒计时都作废
watch(method, () => {
  code.value = []
  password.value = ''
  fieldError.value = null
  resendSeconds.value = 0
})

// 框弹出时方式还没取回、没有输入框，初始焦点落不到它上面：选定密码或认证器、框渲染出来之后再聚焦（密码框、验证码第一格）
watch(usesPassword, (next) => {
  if (next)
    passwordInput.value?.focus()
}, { flush: 'post' })

// 认证器同理，落到验证码第一格
watch(usesTotp, (next) => {
  if (next)
    codeCells.value?.querySelector<HTMLInputElement>(FIRST_CELL_SELECTOR)?.focus()
}, { flush: 'post' })

const initialFocus = computed(() => usesPassword.value
  ? 'input[name=password]'
  : usesTotp.value
    ? FIRST_CELL_SELECTOR
    : undefined)

/** 给邮箱或短信发验证码，发出后发送钮进入倒计时 */
async function sendCode() {
  // 密码与认证器没有码可发
  if (!method.value || !sendsCode.value)
    return
  sending.value = true
  try {
    const result = await authApi.sendStepUpCode({ method: method.value })
    toast.success(method.value === 'Email'
      ? t('component.step_up.code_sent_email')
      : t('component.step_up.code_sent_phone'))
    // 倒计时最多 60 秒；码的有效期更短时，一过期就能重发
    resendSeconds.value = Math.min(result.expiresInSeconds, 60)
  }
  catch (error) {
    toast.danger(messageOf(error))
  }
  finally {
    sending.value = false
  }
}

/** 校验输入并提交验证，通过后交回新令牌，让等着的原调用重放 */
async function verify() {
  // 方式还没取回或正在验证时不提交，防连点
  if (!method.value || verifying.value)
    return
  const secret = usesPassword.value ? password.value : codeText.value
  // 没填齐的先在本地拦下，报在字段下方
  if (usesPassword.value && !secret) {
    fieldError.value = t('component.step_up.password_required')
    return
  }
  if (!usesPassword.value && secret.length !== CODE_LENGTH) {
    fieldError.value = t('component.step_up.code_required')
    return
  }
  verifying.value = true
  fieldError.value = null
  try {
    // 通过即换上新会话，再把新令牌交给等着的请求
    const token = await auth.stepUp(method.value, secret)
    open.value = false
    settleStepUp(token)
  }
  catch (error) {
    // 连错用完：会话已吊销，请求层回登录页，这里只收场
    if (error instanceof ApiError && error.code === ErrorCodes.stepUpExhausted) {
      open.value = false
      settleStepUp(null)
      toast.danger(error.message)
      return
    }
    // 码错或密码错：框留着，清掉输入重填，错误文字里带剩余次数
    code.value = []
    password.value = ''
    fieldError.value = messageOf(error)
  }
  finally {
    verifying.value = false
  }
}

/** 单选、不许清空：只会收到列表里的一个方式 */
function onMethodChange(value: unknown) {
  const next = methods.value.find(m => m === value)
  if (next)
    method.value = next
}

/** 框的开关变化：用户自己关掉即取消，原调用以原来的错误结束 */
function onShowChange(value: boolean) {
  open.value = value
  // 还有请求在等才按取消交割；验证通过的已经交割过，不再交一次
  if (!value && prompt.value)
    settleStepUp(null)
}
</script>

<template>
  <XEditModal
    :show="open"
    :title="t('component.step_up.title')"
    :width="440"
    :loading="verifying"
    :save-disabled="loading || !method"
    :save-text="t('component.step_up.verify')"
    :form-id="formId"
    :initial-focus="initialFocus"
    @update:show="onShowChange"
  >
    <XhFormRoot :id="formId" class="step-up-form" novalidate @submit="verify">
      <p class="step-up-description">
        {{ description }}
      </p>
      <XhAlertRoot v-if="!loading && methods.length === 0" tone="warning">
        <XhAlertIndicator>
          <Icon icon="lucide:triangle-alert" />
        </XhAlertIndicator>
        <XhAlertContent>
          <XhAlertTitle>{{ t('component.step_up.no_method_title') }}</XhAlertTitle>
          <XhAlertDescription>{{ t('component.step_up.no_method') }}</XhAlertDescription>
        </XhAlertContent>
      </XhAlertRoot>
      <template v-else-if="method">
        <XhFieldRoot>
          <XFieldLabel :help="t('component.step_up.method_help')">
            {{ t('component.step_up.method') }}
          </XFieldLabel>
          <XhFieldControl>
            <XSelect :value="method" name="method" :options="methodOptions" :disabled="methods.length < 2" @update:value="onMethodChange" />
          </XhFieldControl>
        </XhFieldRoot>
        <XhFieldRoot v-if="usesPassword" :invalid="!!fieldError" required>
          <XFieldLabel :help="t('component.step_up.password_help')">
            {{ t('component.step_up.password') }}
          </XFieldLabel>
          <XhFieldControl>
            <XInput ref="passwordInput" v-model:value="password" name="password" type="password" autocomplete="current-password" />
          </XhFieldControl>
          <XhFieldErrorText v-if="fieldError">
            {{ fieldError }}
          </XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot v-else :invalid="!!fieldError" required>
          <XFieldLabel :help="codeHelp">
            {{ t('component.step_up.code') }}
          </XFieldLabel>
          <!-- 布局层留在控件外面：发码钮不是输入控件，放在字段控件旁边 -->
          <div class="step-up-code-row">
            <XhFieldControl>
              <XhPinInputRoot v-model:value="code" :length="CODE_LENGTH" otp @value-complete="verify">
                <!-- 格间距长在格子自己身上，这层包裹只负责排成一行 -->
                <div ref="codeCells" class="step-up-cells">
                  <XhPinInputInput v-for="i in CODE_LENGTH" :key="i" :index="i - 1" />
                </div>
              </XhPinInputRoot>
            </XhFieldControl>
            <XhButton
              v-if="sendsCode"
              type="button"
              size="sm"
              variant="outline"
              :loading="sending"
              :disabled="resendSeconds > 0"
              @click="sendCode"
            >
              <XhButtonIndicator />
              <XhButtonLabel>
                <!-- 倒计时嵌在按钮里：字色与字号跟着按钮走 -->
                <XhTimerRoot
                  v-if="resendSeconds > 0"
                  v-slot="{ value }"
                  :value="resendSeconds * 1000"
                  :precision="3"
                  class="step-up-timer"
                  @complete="resendSeconds = 0"
                >
                  <XhTimerDisplay>{{ Math.ceil(value / 1000) }}s</XhTimerDisplay>
                </XhTimerRoot>
                <template v-else>
                  {{ t('component.step_up.send_code') }}
                </template>
              </XhButtonLabel>
            </XhButton>
          </div>
          <XhFieldErrorText v-if="fieldError">
            {{ fieldError }}
          </XhFieldErrorText>
        </XhFieldRoot>
      </template>
    </XhFormRoot>
  </XEditModal>
</template>

<style scoped>
.step-up-form {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-4);
}

.step-up-description {
  margin: 0;
  color: var(--xh-fg-muted);
  font-size: var(--xh-font-size-sm);
}

.step-up-code-row {
  display: flex;
  flex-wrap: wrap;
  gap: var(--xh-space-3);
  align-items: center;
}

.step-up-cells {
  display: flex;
}

/* 字号写 1em 跟按钮走；写 inherit 继承的是父级的同名变量（没有），会退回标题档 */
.step-up-timer {
  --xh-timer-fg: currentcolor;
  --xh-timer-display-fg: currentcolor;
  --xh-timer-completed-fg: currentcolor;
  --xh-timer-digit-font-size: 1em;
}
</style>
