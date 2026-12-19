<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { FormRules } from '@xihan-ui/headless'
import { XhButton, XhFieldControl, XhFieldLabel, XhFieldRoot, XhFormFieldGroup, XhFormRoot, XhFormSubmitTrigger, XhPinInputInput, XhPinInputRoot } from '@xihan-ui/vue'
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XInput } from '~/components'
import { toast } from '~/composables'
import { useTheme } from '~/hooks'
import { Icon } from '~/iconify'
import { useAppContext, useAuthStore } from '~/stores'
import CodeCountdown from '../shared/CodeCountdown.vue'
import { OTP_CODE_LENGTH, splitPinCode } from '../shared/pin-code'
import { useAuthFormInvalid } from './use-auth-form-invalid'

defineOptions({ name: 'CodeLoginPage' })

const { isDark } = useTheme()
const { t } = useI18n()
const authStore = useAuthStore()
const { apis } = useAppContext()
/** 重发倒计时这一轮的时长，大于 0 即正在倒计时 */
const resendSeconds = ref(0)

const formData = ref({
  tenant: '',
  phone: '',
  code: '',
})

/**
 * 验证码的逐格值。表单里的 code 是拼接后的串（规则按长度校验、发码接口回填调试码都用它），
 * 格子这边是逐格数组，两边在此互转：格子每次改动把串写回表单，表单的串被外部整份改写
 * （回填调试码）时再拆回格子。用户逐格编辑不经串往返——见 splitPinCode 的说明
 */
const codeCells = ref<string[]>([])

watch(() => formData.value.code, (code) => {
  if (code !== codeCells.value.join(''))
    codeCells.value = splitPinCode(code, OTP_CODE_LENGTH)
})

// 规则写成 computed：文案要跟着语言切换。组件库按 rule.message 优先、
// 没写则回落 validateMessages 模板，这里逐条给了文案就不需要模板
const rules = computed<FormRules<typeof formData.value>>(() => ({
  phone: [
    {
      required: true,
      message: t('page.auth.phone_placeholder'),
    },
    {
      pattern: /^\d{11}$/,
      message: t('page.auth.phone_invalid'),
    },
  ],
  code: [
    {
      required: true,
      message: t('page.auth.code_required'),
    },
    // 组件库按 min/max 比长度，没有 len 这一档；两端同值即定长
    {
      min: OTP_CODE_LENGTH,
      max: OTP_CODE_LENGTH,
      message: t('page.auth.code_length_tip'),
    },
  ],
}))

/**
 * 发验证码，先就地校验手机号格式
 * 表单没有公开的单字段校验，提交仍走整表校验
 */
function handleSendCode() {
  if (!/^\d{11}$/.test(formData.value.phone)) {
    toast.warning(t('page.auth.phone_invalid'))
    return
  }
  void (async () => {
    try {
      const response = await apis.sendPhoneLoginCodeApi(formData.value.phone, formData.value.tenant || undefined)
      // 发出去了才开始重发倒计时
      resendSeconds.value = 60
      if (response.debugCode) {
        formData.value.code = response.debugCode
      }
      toast.success(t('page.auth.code_sent'))
    }
    catch (err: unknown) {
      const error = err as { message?: string }
      toast.danger(error?.message || t('page.auth.code_send_failed'))
    }
  })()
}

/**
 * 表单校验通过后提交；被拦下走 invalid
 * 返回的 Promise 交给表单：落定前提交钮报在途、不重复提交；失败在这里接住
 */
async function onSubmit() {
  try {
    await authStore.loginByPhoneCode({
      tenant: formData.value.tenant || undefined,
      phone: formData.value.phone,
      code: formData.value.code,
    })
  }
  catch (err: unknown) {
    const error = err as { message?: string }
    if (error?.message) {
      toast.danger(error.message)
    }
  }
}

const onAuthInvalid = useAuthFormInvalid()
</script>

<template>
  <div class="py-1">
    <div class="mb-8">
      <p
        class="mt-3 auth-body"
        :class="isDark ? 'text-gray-300' : 'text-[hsl(var(--muted-foreground))]'"
      >
        {{ t('page.auth.code_login_subtitle') }}
      </p>
    </div>

    <!-- 校验归表单：通过才发 submit，被拦下的错误由各字段的 error-text 自己显 -->
    <XhFormRoot
      v-model:values="formData"
      :rules="rules"
      validate-on="blur"
      @invalid="onAuthInvalid"
      @submit="onSubmit"
    >
      <!-- 字段靠占位文案表意，标签只留给读屏
           账号属于注册地租户：租户账号填租户 ID，平台账号留空（同密码登录） -->
      <XhFormFieldGroup name="tenant" class="!mb-6">
        <XhFieldRoot>
          <XhFieldLabel class="sr-only">
            {{ t('page.login.tenant') }}
          </XhFieldLabel>
          <XhFieldControl>
            <XInput
              v-model:value="formData.tenant"
              size="lg"
              :placeholder="t('page.login.tenant_placeholder')"
              autocomplete="organization"
            >
              <template #prefix>
                <Icon icon="lucide:building-2" />
              </template>
            </XInput>
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormFieldGroup>
      <XhFormFieldGroup v-slot="{ value, setValue }" name="phone" class="!mb-6">
        <XhFieldRoot>
          <XhFieldLabel class="sr-only">
            {{ t('page.auth.phone_placeholder') }}
          </XhFieldLabel>
          <XhFieldControl>
            <XInput
              size="lg"
              :value="(value as string)"
              :placeholder="t('page.auth.phone_placeholder')"
              :max-length="11"
              @update:value="setValue"
            >
              <template #prefix>
                <Icon icon="lucide:smartphone" />
              </template>
            </XInput>
          </XhFieldControl>
        </XhFieldRoot>
      </XhFormFieldGroup>

      <XhFormFieldGroup v-slot="{ setValue }" name="code" class="!mb-6">
        <XhFieldRoot>
          <XhFieldLabel class="sr-only">
            {{ t('page.auth.code_required') }}
          </XhFieldLabel>
          <!-- 布局层留在控件外面：六格与发码钮同一行，放不下时钮换到下一行靠右
               格子取缺省档：正方格的缺省档与 lg 档文本框、发码钮同一个控件高度，lg 档格子会高出一截 -->
          <div class="auth-code-row">
            <XhFieldControl>
              <XhPinInputRoot
                v-model:value="codeCells"
                :length="OTP_CODE_LENGTH"
                type="numeric"
                otp
                @value-change="setValue($event.valueAsString)"
              >
                <!-- 格间距长在格子自己身上，这层包裹只负责排成一行 -->
                <div style="display: flex">
                  <XhPinInputInput v-for="i in OTP_CODE_LENGTH" :key="i" :index="i - 1" />
                </div>
              </XhPinInputRoot>
            </XhFieldControl>
            <XhButton
              tone="brand"
              variant="outline"
              :disabled="resendSeconds > 0"
              size="lg"
              class="min-w-38"
              @click="handleSendCode"
            >
              <CodeCountdown v-if="resendSeconds > 0" :seconds="resendSeconds" @finish="resendSeconds = 0" />
              <template v-else>
                {{ t('page.auth.send_code') }}
              </template>
            </XhButton>
          </div>
        </XhFieldRoot>
      </XhFormFieldGroup>

      <XhFormSubmitTrigger class="auth-submit">
        {{ t('page.login.login_btn') }}
      </XhFormSubmitTrigger>
    </XhFormRoot>
  </div>
</template>
