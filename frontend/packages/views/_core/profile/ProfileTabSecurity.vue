<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { FormRules } from '@xihan-ui/headless'

import type { PasswordPolicy, UserProfile } from '~/types'
import { XhAlertContent, XhAlertDescription, XhAlertIndicator, XhAlertRoot, XhAlertTitle, XhButton, XhButtonIndicator, XhButtonLabel, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFormFieldGroup, XhFormRoot, XhMatrixCode, XhPinInputInput, XhPinInputRoot, XhSwitch, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, onMounted, ref, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XInput, XTooltip } from '~/components'
import { dialog, toast, useFieldErrors } from '~/composables'
import { LOGIN_PATH } from '~/constants'
import { Icon } from '~/iconify'
import { ApiError } from '~/request'
import { useAccessStore, useAppContext, useUserStore } from '~/stores'
import { copyToClipboard, downloadBlob, formatDate, passwordPolicyError } from '~/utils'
import CodeCountdown from '../shared/CodeCountdown.vue'
import ProfilePasskeys from './ProfilePasskeys.vue'

/**
 * 账号安全页签：修改密码、两步验证、恢复码、通行密钥，以及停用或注销账号
 *
 * 两步验证的认证器、邮箱、手机各自开关；改动后经 updated 让个人中心重取资料
 * 停用或注销成功后会话已被服务端吊销，清掉本地登录态并整页回登录页
 */
defineOptions({ name: 'ProfileTabSecurity' })

const props = defineProps<{ profile: UserProfile | null }>()
const emit = defineEmits<{ updated: [] }>()

const { t } = useI18n()
const { apis } = useAppContext()

/** 服务端错误取本地化后的 detail（不带错误码前缀），其余取 message */
function messageOf(error: unknown): string | undefined {
  return error instanceof ApiError
    ? error.detail
    : (error as Error | undefined)?.message
}

// ==================== 2FA flags 常量（与后端 [Flags] 枚举对应） ====================

const TF_TOTP = 1
const TF_EMAIL = 2
const TF_PHONE = 4

// ==================== 密码 ====================

const pwdSaving = ref(false)
const pwdForm = ref({
  oldPassword: '',
  newPassword: '',
  confirmPassword: '',
})
/** 设新密码的规则：取到登录页配置之前为空 */
const passwordPolicy = ref<null | PasswordPolicy>(null)

// 进页签先取密码规则，供新密码即时提示；取不到只影响提示，提交时后端照样校验
onMounted(async () => {
  try {
    passwordPolicy.value = (await apis.getLoginConfigApi()).passwordPolicy
  }
  catch (error) {
    toast.danger((error as Error)?.message || t('page.auth.load_config_failed'))
  }
})

// 校验时机由表单的 validate-on 统一定；确认密码挂 deps，先填它、再改新密码时跟着重验
const pwdRules = computed<FormRules<typeof pwdForm.value>>(() => ({
  oldPassword: [
    {
      required: true,
      message: t('component.profile.security.rule_old_password_required'),
    },
  ],
  newPassword: [
    {
      required: true,
      message: t('component.profile.security.rule_new_password_required'),
    },
    {
      // 按登录页配置里的密码规则提示（后端按同一份校验）；规则没取到或空值时只按上面那条 required
      validator: (value) => {
        const password = String(value ?? '')
        return password && passwordPolicy.value
          ? passwordPolicyError(password, passwordPolicy.value, t)
          : null
      },
    },
  ],
  confirmPassword: [
    {
      required: true,
      message: t('component.profile.security.rule_confirm_password_required'),
    },
    {
      deps: ['newPassword'],
      validator: (value, values) =>
        value === values.newPassword
          ? null
          : t('component.profile.security.rule_password_mismatch'),
    },
  ],
}))
/** 修改密码；表单校验通过才会走到这里 */
async function onSubmit() {
  if (!props.profile)
    return
  pwdSaving.value = true
  try {
    await apis.changePasswordApi({
      oldPassword: pwdForm.value.oldPassword,
      newPassword: pwdForm.value.newPassword,
    })
    toast.success(t('component.profile.security.msg_password_updated'))
    // 改好即清空三个密码框，不把密码留在页面上
    pwdForm.value = {
      oldPassword: '',
      newPassword: '',
      confirmPassword: '',
    }
    emit('updated')
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.security.err_password_change_failed'))
  }
  finally {
    pwdSaving.value = false
  }
}

// ==================== 2FA 多方式独立开关 ====================

const tfMethods = computed(() => props.profile?.twoFactorMethod ?? 0)
const hasTotpEnabled = computed(() => (tfMethods.value & TF_TOTP) !== 0)

// ==================== 恢复码 ====================

/** 刚生成的一组恢复码：明文只在这一次的响应里，离开本页即不再显示 */
const recoveryCodes = ref<string[] | null>(null)
const recoveryLoading = ref(false)
const recoveryRemaining = computed(() => props.profile?.recoveryCodesRemaining ?? 0)
const recoveryGenerated = computed(() => Boolean(props.profile?.recoveryCodesGeneratedAt))

// 双因素整体关掉时恢复码已在服务端作废，刚生成的这组也收起
watch(() => props.profile?.twoFactorEnabled, (enabled) => {
  if (!enabled)
    recoveryCodes.value = null
})

/** 生成一组恢复码并显示，旧的那组同时作废 */
async function generateRecoveryCodes() {
  recoveryLoading.value = true
  try {
    recoveryCodes.value = (await apis.generateRecoveryCodesApi()).codes
    toast.success(t('component.profile.security.msg_recovery_generated'))
    emit('updated')
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.security.err_recovery_failed'))
  }
  finally {
    recoveryLoading.value = false
  }
}

/** 已经有过一组时先确认：重新生成即作废旧的那组 */
function startGenerateRecoveryCodes() {
  // 从没生成过，没有旧码会作废，直接生成
  if (!recoveryGenerated.value) {
    void generateRecoveryCodes()
    return
  }
  void dialog.confirm({
    badge: 'warning',
    title: t('component.profile.security.recovery_regenerate_title'),
    content: t('component.profile.security.recovery_regenerate_content'),
    okText: t('component.profile.security.recovery_regenerate'),
    cancelText: t('common.actions.cancel'),
    onOk: generateRecoveryCodes,
  })
}

/** 复制刚生成的这组恢复码，一行一个 */
function copyRecoveryCodes() {
  if (!recoveryCodes.value)
    return
  void copyToClipboard(recoveryCodes.value.join('\n')).then(() => toast.success(t('component.profile.security.msg_copied')))
}

/** 把刚生成的这组恢复码存成文本文件 */
function downloadRecoveryCodes() {
  if (!recoveryCodes.value)
    return
  downloadBlob(new Blob([`${recoveryCodes.value.join('\n')}\n`], { type: 'text/plain;charset=utf-8' }), 'recovery-codes.txt')
}
const hasEmailEnabled = computed(() => (tfMethods.value & TF_EMAIL) !== 0)
const hasPhoneEnabled = computed(() => (tfMethods.value & TF_PHONE) !== 0)
const enabledCount = computed(() => {
  let c = 0
  if (hasTotpEnabled.value)
    c++
  if (hasEmailEnabled.value)
    c++
  if (hasPhoneEnabled.value)
    c++
  return c
})

const tfLoading = ref(false)

// TOTP 设置
const tfTotpSetup = ref<{ sharedKey: string, authenticatorUri: string } | null>(null)
const tfTotpSettingUp = ref(false)
const tfTotpCode = ref<string[]>([])
const tfTotpCodeStr = computed(() => tfTotpCode.value.join(''))

// 邮箱/手机 设置
const tfEmailSettingUp = ref(false)
const tfPhoneSettingUp = ref(false)
const tfEmailCode = ref<string[]>([])
const tfPhoneCode = ref<string[]>([])
const tfEmailCodeStr = computed(() => tfEmailCode.value.join(''))
const tfPhoneCodeStr = computed(() => tfPhoneCode.value.join(''))

/** 正在关闭哪一种双因素（取上面的 TF_*），0 即没在关 */
const tfDisableTarget = ref(0)
const tfDisableCode = ref<string[]>([])
const tfDisableCodeStr = computed(() => tfDisableCode.value.join(''))

// 倒计时
/** 重发倒计时这一轮的时长，大于 0 即正在倒计时 */
const tfResendSeconds = ref(0)

/** 停掉倒计时，重发按钮立刻可按 */
function clearCountdown() {
  tfResendSeconds.value = 0
}

// -- TOTP 启用流程 --

/** 开始绑定认证器：展开设置区并取密钥与二维码，这时还没启用 */
async function startTotpSetup() {
  tfTotpSettingUp.value = true
  tfTotpCode.value = []
  tfTotpSetup.value = null
  tfLoading.value = true
  try {
    tfTotpSetup.value = await apis.setup2FAApi()
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.security.err_init_failed'))
    // 没取到密钥就没有二维码可扫，收起设置区，开关回到关
    tfTotpSettingUp.value = false
  }
  finally {
    tfLoading.value = false
  }
}

/** 凭认证器上的六位码启用认证器双因素 */
async function confirmEnableTotp() {
  // 没输满时按钮是禁用的，输满即自动提交
  if (tfTotpCodeStr.value.length < 6)
    return
  tfLoading.value = true
  try {
    await apis.enable2FAApi(TF_TOTP, tfTotpCodeStr.value)
    toast.success(t('component.profile.security.msg_totp_enabled'))
    tfTotpSetup.value = null
    tfTotpCode.value = []
    tfTotpSettingUp.value = false
    emit('updated')
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.security.err_enable_failed'))
  }
  finally {
    tfLoading.value = false
  }
}

/** 放弃绑定认证器，没确认过的密钥不生效 */
function cancelTotpSetup() {
  tfTotpSettingUp.value = false
  tfTotpSetup.value = null
  tfTotpCode.value = []
}

// -- 邮箱/手机 启用流程 --

/** 往已验证的邮箱或手机发启用双因素的验证码，并开始重发倒计时 */
async function sendSetupCode(method: number) {
  tfLoading.value = true
  try {
    const res = await apis.send2FASetupCodeApi(method)
    toast.success(method === TF_EMAIL
      ? t('component.profile.security.msg_code_sent_email')
      : t('component.profile.security.msg_code_sent_phone'))
    // 倒计时最长 60 秒，码的有效期更短时按有效期
    tfResendSeconds.value = Math.min(res.expiresInSeconds, 60)
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.security.err_code_send_failed'))
  }
  finally {
    tfLoading.value = false
  }
}

/** 开始启用邮箱双因素：展开填码区并立即发码 */
function startEmailSetup() {
  tfEmailSettingUp.value = true
  tfEmailCode.value = []
  clearCountdown()
  sendSetupCode(TF_EMAIL)
}

/** 开始启用手机双因素：展开填码区并立即发码 */
function startPhoneSetup() {
  tfPhoneSettingUp.value = true
  tfPhoneCode.value = []
  clearCountdown()
  sendSetupCode(TF_PHONE)
}

/** 凭邮箱收到的码启用邮箱双因素 */
async function confirmEnableEmail() {
  // 没输满时按钮是禁用的，输满即自动提交
  if (tfEmailCodeStr.value.length < 6)
    return
  tfLoading.value = true
  try {
    await apis.enable2FAApi(TF_EMAIL, tfEmailCodeStr.value)
    toast.success(t('component.profile.security.msg_email_2fa_enabled'))
    tfEmailSettingUp.value = false
    tfEmailCode.value = []
    clearCountdown()
    emit('updated')
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.security.err_enable_failed'))
  }
  finally {
    tfLoading.value = false
  }
}

/** 凭手机收到的码启用手机双因素 */
async function confirmEnablePhone() {
  // 没输满时按钮是禁用的，输满即自动提交
  if (tfPhoneCodeStr.value.length < 6)
    return
  tfLoading.value = true
  try {
    await apis.enable2FAApi(TF_PHONE, tfPhoneCodeStr.value)
    toast.success(t('component.profile.security.msg_phone_2fa_enabled'))
    tfPhoneSettingUp.value = false
    tfPhoneCode.value = []
    clearCountdown()
    emit('updated')
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.security.err_enable_failed'))
  }
  finally {
    tfLoading.value = false
  }
}

/** 收起邮箱的填码区 */
function cancelEmailSetup() {
  tfEmailSettingUp.value = false
  tfEmailCode.value = []
  clearCountdown()
}

/** 收起手机的填码区 */
function cancelPhoneSetup() {
  tfPhoneSettingUp.value = false
  tfPhoneCode.value = []
  clearCountdown()
}

// -- 禁用流程 --

/** 开始关闭一种双因素：展开填码区，凭验证码确认后才真正关掉 */
function startDisable(method: number) {
  tfDisableTarget.value = method
  tfDisableCode.value = []
  clearCountdown()
  // 认证器自己会出码，只有邮箱与手机要先发
  if (method !== TF_TOTP) {
    sendDisableCode(method)
  }
}

/** 发关闭邮箱或手机双因素用的验证码，并开始重发倒计时 */
async function sendDisableCode(method: number) {
  tfLoading.value = true
  try {
    const res = await apis.send2FASetupCodeApi(method)
    toast.success(t('component.profile.security.msg_code_sent'))
    tfResendSeconds.value = Math.min(res.expiresInSeconds, 60)
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.security.err_code_send_failed'))
  }
  finally {
    tfLoading.value = false
  }
}

/** 凭验证码关掉正在操作的这种双因素 */
async function confirmDisable() {
  // 没输满时按钮是禁用的，输满即自动提交
  if (tfDisableCodeStr.value.length < 6)
    return
  tfLoading.value = true
  try {
    await apis.disable2FAApi(tfDisableTarget.value, tfDisableCodeStr.value)
    toast.success(t('component.profile.security.msg_disabled'))
    tfDisableTarget.value = 0
    tfDisableCode.value = []
    clearCountdown()
    emit('updated')
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || t('component.profile.security.err_disable_failed'))
  }
  finally {
    tfLoading.value = false
  }
}

/** 放弃关闭，收起填码区 */
function cancelDisable() {
  tfDisableTarget.value = 0
  tfDisableCode.value = []
  clearCountdown()
}

// ==================== 账号管理 ====================

/** 停用/注销成功后：清理本地凭证与用户态（会话已被服务端吊销），再整页跳登录 */
function cleanupAuthAndRedirect() {
  try {
    useAccessStore().$reset()
    useUserStore().$reset()
  }
  catch {
    // 清理失败不阻断跳转，整页导航会重建全部内存态
  }
  window.location.href = LOGIN_PATH
}
const accountActionLoading = ref(false)

/** 停用与注销共用一张凭当前密码确认的弹窗；为空即关着 */
const accountAction = ref<'deactivate' | 'delete' | null>(null)
const accountPassword = ref('')
const accountFormId = useId()
const accountErrors = useFieldErrors({
  validate: () => ({
    password: !accountPassword.value && t('component.profile.security.warn_password_required'),
  }),
  root: accountFormId,
})

/** 打开停用或注销的确认弹窗，清掉上次填的密码与错误 */
function openAccountAction(action: 'deactivate' | 'delete') {
  accountPassword.value = ''
  accountErrors.clear()
  accountAction.value = action
}

/** 点「停用账号」 */
function handleDeactivateAccount() {
  openAccountAction('deactivate')
}

/** 点「注销账号」 */
function handleDeleteAccount() {
  openAccountAction('delete')
}

/** 没填密码挂在字段下方；被拒提示后端文案，弹窗留着让用户改 */
async function submitAccountAction() {
  const action = accountAction.value
  if (!action || !accountErrors.check())
    return
  accountActionLoading.value = true
  try {
    if (action === 'deactivate') {
      await apis.deactivateAccountApi(accountPassword.value)
      toast.success(t('component.profile.security.msg_account_deactivated'))
    }
    else {
      await apis.deleteAccountApi(accountPassword.value)
      toast.success(t('component.profile.security.msg_account_deleted'))
    }
    accountAction.value = null
    // 留一会儿让用户看到成功提示，再清登录态回登录页
    setTimeout(() => {
      cleanupAuthAndRedirect()
    }, 1500)
  }
  catch (e: unknown) {
    toast.danger(messageOf(e) || (action === 'deactivate'
      ? t('component.profile.security.err_deactivate_failed')
      : t('component.profile.security.err_delete_failed')))
  }
  finally {
    accountActionLoading.value = false
  }
}
</script>

<template>
  <div class="pf-tab-body">
    <!-- 修改密码 -->
    <section class="pf-section">
      <div class="pf-section__head">
        <div class="pf-section__heading">
          <div class="pf-section__title">
            <Icon icon="lucide:key-round" width="16" />
            <span>{{ t('component.profile.security.section_change_password') }}</span>
          </div>
          <div class="pf-section__desc">
            {{ t('component.profile.security.section_change_password_desc') }}
          </div>
        </div>
        <div v-if="profile?.lastPasswordChangeTime" class="pf-section__extra pf-hint">
          {{ t('component.profile.security.last_changed', { time: formatDate(profile.lastPasswordChangeTime) }) }}
        </div>
      </div>
      <div class="pf-section__body">
        <div class="pf-pwd">
          <XhFormRoot
            v-model:values="pwdForm"
            :rules="pwdRules"
            validate-on="blur"
            class="pf-pwd__form"
            @submit="onSubmit"
          >
            <XhFormFieldGroup name="oldPassword">
              <XhFieldRoot>
                <!-- 三个字段靠占位文案表意，标签只留给读屏 -->
                <XhFieldLabel class="sr-only">
                  {{ t('component.profile.security.old_password_placeholder') }}
                </XhFieldLabel>
                <XhFieldControl>
                  <XInput v-model:value="pwdForm.oldPassword" type="password" :placeholder="t('component.profile.security.old_password_placeholder')" />
                </XhFieldControl>
                <XhFieldErrorText />
              </XhFieldRoot>
            </XhFormFieldGroup>
            <XhFormFieldGroup name="newPassword">
              <XhFieldRoot>
                <!-- 三个字段靠占位文案表意，标签只留给读屏 -->
                <XhFieldLabel class="sr-only">
                  {{ t('component.profile.security.new_password_placeholder') }}
                </XhFieldLabel>
                <XhFieldControl>
                  <XInput v-model:value="pwdForm.newPassword" type="password" :placeholder="t('component.profile.security.new_password_placeholder')" />
                </XhFieldControl>
                <XhFieldErrorText />
              </XhFieldRoot>
            </XhFormFieldGroup>
            <XhFormFieldGroup name="confirmPassword">
              <XhFieldRoot>
                <!-- 三个字段靠占位文案表意，标签只留给读屏 -->
                <XhFieldLabel class="sr-only">
                  {{ t('component.profile.security.confirm_password_placeholder') }}
                </XhFieldLabel>
                <XhFieldControl>
                  <XInput v-model:value="pwdForm.confirmPassword" type="password" :placeholder="t('component.profile.security.confirm_password_placeholder')" />
                </XhFieldControl>
                <XhFieldErrorText />
              </XhFieldRoot>
            </XhFormFieldGroup>
            <XhButton variant="subtle" class="pf-pwd__submit" type="submit" tone="brand" :loading="pwdSaving">
              <XhButtonIndicator />
              <XhButtonLabel>{{ t('component.profile.security.btn_update_password') }}</XhButtonLabel>
            </XhButton>
          </XhFormRoot>
        </div>
      </div>
    </section>

    <!-- 两步验证 -->
    <section class="pf-section">
      <div class="pf-section__head">
        <div class="pf-section__heading">
          <div class="pf-section__title">
            <Icon icon="lucide:shield-check" width="16" />
            <span>{{ t('component.profile.security.section_2fa') }}</span>
          </div>
          <div class="pf-section__desc">
            {{ t('component.profile.security.section_2fa_desc') }}
          </div>
        </div>
        <div v-if="enabledCount > 0" class="pf-section__extra">
          <XhTagRoot variant="subtle" tone="success" size="sm">
            <XhTagLabel>
              {{ t('component.profile.security.enabled_count', { count: enabledCount }) }}
            </XhTagLabel>
          </XhTagRoot>
        </div>
      </div>
      <div class="pf-section__body">
        <!-- TOTP 方式 -->
        <div class="pf-setting-row pf-setting-row--wrap pf-2fa-method" :class="{ 'is-on': hasTotpEnabled }">
          <span class="pf-2fa-icon"><Icon icon="lucide:smartphone" width="18" /></span>
          <div class="pf-setting-row__main">
            <div class="pf-setting-row__label">
              <span>{{ t('component.profile.security.totp_method') }}</span>
              <XhTagRoot v-if="hasTotpEnabled" variant="subtle" tone="success" size="sm">
                <XhTagLabel>
                  {{ t('component.profile.security.tag_enabled') }}
                </XhTagLabel>
              </XhTagRoot>
            </div>
            <div class="pf-setting-row__desc">
              {{ t('component.profile.security.totp_desc') }}
            </div>
          </div>
          <div class="pf-setting-row__control">
            <XhSwitch
              :checked="hasTotpEnabled"
              :aria-label="t('component.profile.security.totp_method')"
              :loading="tfLoading && (tfTotpSettingUp || tfDisableTarget === TF_TOTP)"
              @update:checked="(v: boolean) => v ? startTotpSetup() : startDisable(TF_TOTP)"
            />
          </div>

          <!-- TOTP 设置中 -->
          <template v-if="tfTotpSettingUp && !hasTotpEnabled">
            <div v-if="tfTotpSetup" class="pf-inline-form pf-2fa-setup">
              <div class="pf-2fa-qr">
                <!-- 容器自带白底，码自己的底色让开；宽度经 pixelSize 给，静区归容器内边距 -->
                <XhMatrixCode
                  :value="tfTotpSetup.authenticatorUri"
                  :pixel-size="120"
                  :margin="0"
                  level="M"
                  :label="t('component.profile.security.scan_qr')"
                  style="--xh-matrix-code-bg: transparent"
                />
                <span class="pf-hint">{{ t('component.profile.security.scan_qr') }}</span>
              </div>
              <div class="pf-2fa-manual">
                <span class="pf-hint">{{ t('component.profile.security.manual_key') }}</span>
                <div class="pf-secret-row">
                  <code class="pf-secret">{{ tfTotpSetup.sharedKey }}</code>
                  <XTooltip :content="t('component.profile.security.copy_key')">
                    <XhButton size="sm" variant="ghost" icon-only :aria-label="t('component.profile.security.copy_key')" @click="copyToClipboard(tfTotpSetup.sharedKey).then(() => toast.success(t('component.profile.security.msg_copied')))">
                      <span><Icon icon="lucide:copy" /></span>
                    </XhButton>
                  </XTooltip>
                </div>
                <span class="pf-hint mt-(--xh-space-2_5) block">{{ t('component.profile.security.enter_6_digit') }}</span>
                <div class="pf-otp-row">
                  <XhPinInputRoot
                    v-model:value="tfTotpCode"
                    :length="6"
                    otp
                    @value-complete="() => confirmEnableTotp()"
                  >
                    <!-- 格间距长在格子自己身上，这层包裹只负责排成一行 -->
                    <div style="display: flex">
                      <XhPinInputInput v-for="i in 6" :key="i" :index="i - 1" />
                    </div>
                  </XhPinInputRoot>
                  <XhButton variant="subtle" tone="brand" size="sm" :loading="tfLoading" :disabled="tfTotpCodeStr.length < 6" @click="confirmEnableTotp">
                    <XhButtonIndicator />
                    <XhButtonLabel>{{ t('component.profile.security.btn_enable') }}</XhButtonLabel>
                  </XhButton>
                  <XhButton size="sm" variant="ghost" @click="cancelTotpSetup">
                    {{ t('common.actions.cancel') }}
                  </XhButton>
                </div>
              </div>
            </div>
          </template>

          <!-- TOTP 禁用流程 -->
          <template v-if="tfDisableTarget === TF_TOTP">
            <div class="pf-inline-form">
              <XhAlertRoot tone="warning" class="pf-full">
                <XhAlertIndicator>
                  <Icon icon="lucide:triangle-alert" width="16" height="16" />
                </XhAlertIndicator>
                <XhAlertContent>
                  <XhAlertDescription>
                    {{ t('component.profile.security.totp_disable_hint') }}
                  </XhAlertDescription>
                </XhAlertContent>
              </XhAlertRoot>
              <div class="pf-otp-row">
                <XhPinInputRoot
                  v-model:value="tfDisableCode"
                  :length="6"
                  otp
                  @value-complete="() => confirmDisable()"
                >
                  <!-- 格间距长在格子自己身上，这层包裹只负责排成一行 -->
                  <div style="display: flex">
                    <XhPinInputInput v-for="i in 6" :key="i" :index="i - 1" />
                  </div>
                </XhPinInputRoot>
                <XhButton variant="subtle" tone="danger" size="sm" :loading="tfLoading" :disabled="tfDisableCodeStr.length < 6" @click="confirmDisable">
                  <XhButtonIndicator />
                  <XhButtonLabel>{{ t('component.profile.security.btn_disable') }}</XhButtonLabel>
                </XhButton>
                <XhButton size="sm" variant="ghost" @click="cancelDisable">
                  {{ t('common.actions.cancel') }}
                </XhButton>
              </div>
            </div>
          </template>
        </div>

        <!-- 邮箱方式 -->
        <div class="pf-setting-row pf-setting-row--wrap pf-2fa-method" :class="{ 'is-on': hasEmailEnabled }">
          <span class="pf-2fa-icon"><Icon icon="lucide:mail" width="18" /></span>
          <div class="pf-setting-row__main">
            <div class="pf-setting-row__label">
              <span>{{ t('component.profile.security.email_method') }}</span>
              <XhTagRoot v-if="hasEmailEnabled" variant="subtle" tone="success" size="sm">
                <XhTagLabel>
                  {{ t('component.profile.security.tag_enabled') }}
                </XhTagLabel>
              </XhTagRoot>
              <XhTagRoot v-else-if="!profile?.emailVerified" variant="subtle" tone="warning" size="sm">
                <XhTagLabel>
                  {{ t('component.profile.security.tag_unverified') }}
                </XhTagLabel>
              </XhTagRoot>
            </div>
            <div class="pf-setting-row__desc">
              {{ t('component.profile.security.email_method_desc') }}
            </div>
          </div>
          <div class="pf-setting-row__control">
            <XhSwitch
              :checked="hasEmailEnabled"
              :aria-label="t('component.profile.security.email_method')"
              :disabled="!profile?.emailVerified && !hasEmailEnabled"
              :loading="tfLoading && (tfEmailSettingUp || tfDisableTarget === TF_EMAIL)"
              @update:checked="(v: boolean) => v ? startEmailSetup() : startDisable(TF_EMAIL)"
            />
          </div>

          <!-- 邮箱设置中 -->
          <template v-if="tfEmailSettingUp && !hasEmailEnabled">
            <div class="pf-inline-form">
              <div class="pf-hint pf-full">
                {{ t('component.profile.security.code_sent_to', { target: profile?.email }) }}
              </div>
              <div class="pf-otp-row">
                <XhPinInputRoot
                  v-model:value="tfEmailCode"
                  :length="6"
                  otp
                  @value-complete="() => confirmEnableEmail()"
                >
                  <!-- 格间距长在格子自己身上，这层包裹只负责排成一行 -->
                  <div style="display: flex">
                    <XhPinInputInput v-for="i in 6" :key="i" :index="i - 1" />
                  </div>
                </XhPinInputRoot>
                <XhButton variant="subtle" tone="brand" size="sm" :loading="tfLoading" :disabled="tfEmailCodeStr.length < 6" @click="confirmEnableEmail">
                  <XhButtonIndicator />
                  <XhButtonLabel>{{ t('component.profile.security.btn_enable') }}</XhButtonLabel>
                </XhButton>
                <XhButton
                  size="sm" variant="ghost"
                  :disabled="tfResendSeconds > 0"
                  @click="sendSetupCode(TF_EMAIL)"
                >
                  <CodeCountdown v-if="tfResendSeconds > 0" :seconds="tfResendSeconds" @finish="clearCountdown" />
                  <template v-else>
                    {{ t('common.actions.resend') }}
                  </template>
                </XhButton>
                <XhButton size="sm" variant="ghost" @click="cancelEmailSetup">
                  {{ t('common.actions.cancel') }}
                </XhButton>
              </div>
            </div>
          </template>

          <!-- 邮箱禁用流程 -->
          <template v-if="tfDisableTarget === TF_EMAIL">
            <div class="pf-inline-form">
              <XhAlertRoot tone="warning" class="pf-full">
                <XhAlertIndicator>
                  <Icon icon="lucide:triangle-alert" width="16" height="16" />
                </XhAlertIndicator>
                <XhAlertContent>
                  <XhAlertDescription>
                    {{ t('component.profile.security.email_disable_hint') }}
                  </XhAlertDescription>
                </XhAlertContent>
              </XhAlertRoot>
              <div class="pf-otp-row">
                <XhPinInputRoot
                  v-model:value="tfDisableCode"
                  :length="6"
                  otp
                  @value-complete="() => confirmDisable()"
                >
                  <!-- 格间距长在格子自己身上，这层包裹只负责排成一行 -->
                  <div style="display: flex">
                    <XhPinInputInput v-for="i in 6" :key="i" :index="i - 1" />
                  </div>
                </XhPinInputRoot>
                <XhButton variant="subtle" tone="danger" size="sm" :loading="tfLoading" :disabled="tfDisableCodeStr.length < 6" @click="confirmDisable">
                  <XhButtonIndicator />
                  <XhButtonLabel>{{ t('component.profile.security.btn_disable') }}</XhButtonLabel>
                </XhButton>
                <XhButton
                  size="sm" variant="ghost"
                  :disabled="tfResendSeconds > 0"
                  @click="sendDisableCode(TF_EMAIL)"
                >
                  <CodeCountdown v-if="tfResendSeconds > 0" :seconds="tfResendSeconds" @finish="clearCountdown" />
                  <template v-else>
                    {{ t('common.actions.resend') }}
                  </template>
                </XhButton>
                <XhButton size="sm" variant="ghost" @click="cancelDisable">
                  {{ t('common.actions.cancel') }}
                </XhButton>
              </div>
            </div>
          </template>
        </div>

        <!-- 手机方式 -->
        <div class="pf-setting-row pf-setting-row--wrap pf-2fa-method" :class="{ 'is-on': hasPhoneEnabled }">
          <span class="pf-2fa-icon"><Icon icon="lucide:phone" width="18" /></span>
          <div class="pf-setting-row__main">
            <div class="pf-setting-row__label">
              <span>{{ t('component.profile.security.sms_method') }}</span>
              <XhTagRoot v-if="hasPhoneEnabled" variant="subtle" tone="success" size="sm">
                <XhTagLabel>
                  {{ t('component.profile.security.tag_enabled') }}
                </XhTagLabel>
              </XhTagRoot>
              <XhTagRoot v-else-if="!profile?.phoneVerified" variant="subtle" tone="warning" size="sm">
                <XhTagLabel>
                  {{ t('component.profile.security.tag_unverified') }}
                </XhTagLabel>
              </XhTagRoot>
            </div>
            <div class="pf-setting-row__desc">
              {{ t('component.profile.security.sms_method_desc') }}
            </div>
          </div>
          <div class="pf-setting-row__control">
            <XhSwitch
              :checked="hasPhoneEnabled"
              :aria-label="t('component.profile.security.sms_method')"
              :disabled="!profile?.phoneVerified && !hasPhoneEnabled"
              :loading="tfLoading && (tfPhoneSettingUp || tfDisableTarget === TF_PHONE)"
              @update:checked="(v: boolean) => v ? startPhoneSetup() : startDisable(TF_PHONE)"
            />
          </div>

          <!-- 手机设置中 -->
          <template v-if="tfPhoneSettingUp && !hasPhoneEnabled">
            <div class="pf-inline-form">
              <div class="pf-hint pf-full">
                {{ t('component.profile.security.code_sent_to', { target: profile?.phone }) }}
              </div>
              <div class="pf-otp-row">
                <XhPinInputRoot
                  v-model:value="tfPhoneCode"
                  :length="6"
                  otp
                  @value-complete="() => confirmEnablePhone()"
                >
                  <!-- 格间距长在格子自己身上，这层包裹只负责排成一行 -->
                  <div style="display: flex">
                    <XhPinInputInput v-for="i in 6" :key="i" :index="i - 1" />
                  </div>
                </XhPinInputRoot>
                <XhButton variant="subtle" tone="brand" size="sm" :loading="tfLoading" :disabled="tfPhoneCodeStr.length < 6" @click="confirmEnablePhone">
                  <XhButtonIndicator />
                  <XhButtonLabel>{{ t('component.profile.security.btn_enable') }}</XhButtonLabel>
                </XhButton>
                <XhButton
                  size="sm" variant="ghost"
                  :disabled="tfResendSeconds > 0"
                  @click="sendSetupCode(TF_PHONE)"
                >
                  <CodeCountdown v-if="tfResendSeconds > 0" :seconds="tfResendSeconds" @finish="clearCountdown" />
                  <template v-else>
                    {{ t('common.actions.resend') }}
                  </template>
                </XhButton>
                <XhButton size="sm" variant="ghost" @click="cancelPhoneSetup">
                  {{ t('common.actions.cancel') }}
                </XhButton>
              </div>
            </div>
          </template>

          <!-- 手机禁用流程 -->
          <template v-if="tfDisableTarget === TF_PHONE">
            <div class="pf-inline-form">
              <XhAlertRoot tone="warning" class="pf-full">
                <XhAlertIndicator>
                  <Icon icon="lucide:triangle-alert" width="16" height="16" />
                </XhAlertIndicator>
                <XhAlertContent>
                  <XhAlertDescription>
                    {{ t('component.profile.security.phone_disable_hint') }}
                  </XhAlertDescription>
                </XhAlertContent>
              </XhAlertRoot>
              <div class="pf-otp-row">
                <XhPinInputRoot
                  v-model:value="tfDisableCode"
                  :length="6"
                  otp
                  @value-complete="() => confirmDisable()"
                >
                  <!-- 格间距长在格子自己身上，这层包裹只负责排成一行 -->
                  <div style="display: flex">
                    <XhPinInputInput v-for="i in 6" :key="i" :index="i - 1" />
                  </div>
                </XhPinInputRoot>
                <XhButton variant="subtle" tone="danger" size="sm" :loading="tfLoading" :disabled="tfDisableCodeStr.length < 6" @click="confirmDisable">
                  <XhButtonIndicator />
                  <XhButtonLabel>{{ t('component.profile.security.btn_disable') }}</XhButtonLabel>
                </XhButton>
                <XhButton
                  size="sm" variant="ghost"
                  :disabled="tfResendSeconds > 0"
                  @click="sendDisableCode(TF_PHONE)"
                >
                  <CodeCountdown v-if="tfResendSeconds > 0" :seconds="tfResendSeconds" @finish="clearCountdown" />
                  <template v-else>
                    {{ t('common.actions.resend') }}
                  </template>
                </XhButton>
                <XhButton size="sm" variant="ghost" @click="cancelDisable">
                  {{ t('common.actions.cancel') }}
                </XhButton>
              </div>
            </div>
          </template>
        </div>

        <!-- 恢复码：开着双因素时才有；认证器丢了、联系方式换了也能凭它完成登录的第二步 -->
        <div v-if="profile?.twoFactorEnabled" class="pf-setting-row pf-setting-row--wrap pf-2fa-method">
          <span class="pf-2fa-icon"><Icon icon="lucide:life-buoy" width="18" /></span>
          <div class="pf-setting-row__main">
            <div class="pf-setting-row__label">
              <span>{{ t('component.profile.security.recovery_codes') }}</span>
              <XhTagRoot v-if="recoveryGenerated" variant="subtle" :tone="recoveryRemaining > 0 ? 'success' : 'warning'" size="sm">
                <XhTagLabel>
                  {{ t('component.profile.security.recovery_remaining', { count: recoveryRemaining }) }}
                </XhTagLabel>
              </XhTagRoot>
            </div>
            <div class="pf-setting-row__desc">
              {{ t('component.profile.security.recovery_desc') }}
            </div>
          </div>
          <div class="pf-setting-row__control">
            <XhButton size="sm" variant="subtle" :loading="recoveryLoading" @click="startGenerateRecoveryCodes">
              <XhButtonIndicator />
              <XhButtonLabel>{{ recoveryGenerated ? t('component.profile.security.recovery_regenerate') : t('component.profile.security.recovery_generate') }}</XhButtonLabel>
            </XhButton>
          </div>

          <XhAlertRoot v-if="recoveryCodes" tone="warning" class="pf-recovery-alert">
            <XhAlertIndicator>
              <Icon icon="lucide:triangle-alert" width="16" height="16" />
            </XhAlertIndicator>
            <XhAlertContent>
              <XhAlertTitle>{{ t('component.profile.security.recovery_alert_title') }}</XhAlertTitle>
              <XhAlertDescription>
                <ul class="pf-recovery-codes" :aria-label="t('component.profile.security.recovery_codes')">
                  <li v-for="code in recoveryCodes" :key="code">
                    <code>{{ code }}</code>
                  </li>
                </ul>
                <div class="pf-recovery-actions">
                  <XhButton size="sm" variant="subtle" @click="copyRecoveryCodes">
                    <XhButtonLabel>{{ t('component.profile.security.recovery_copy') }}</XhButtonLabel>
                  </XhButton>
                  <XhButton size="sm" variant="subtle" @click="downloadRecoveryCodes">
                    <XhButtonLabel>{{ t('component.profile.security.recovery_download') }}</XhButtonLabel>
                  </XhButton>
                  <XhButton size="sm" variant="ghost" @click="recoveryCodes = null">
                    <XhButtonLabel>{{ t('component.profile.security.recovery_saved') }}</XhButtonLabel>
                  </XhButton>
                </div>
              </XhAlertDescription>
            </XhAlertContent>
          </XhAlertRoot>
        </div>
      </div>
    </section>

    <ProfilePasskeys />

    <!-- 安全状态 -->
    <section class="pf-section">
      <div class="pf-section__head">
        <div class="pf-section__heading">
          <div class="pf-section__title">
            <Icon icon="lucide:shield-alert" width="16" />
            <span>{{ t('component.profile.security.section_security_status') }}</span>
          </div>
          <div class="pf-section__desc">
            {{ t('component.profile.security.section_security_status_desc') }}
          </div>
        </div>
      </div>
      <div class="pf-section__body">
        <div class="pf-info-grid">
          <div class="pf-info-card">
            <span class="pf-info-card__label">{{ t('component.profile.security.label_account_lock') }}</span>
            <span class="pf-info-card__value">
              <XhTagRoot variant="subtle" :tone="profile?.isLocked ? 'danger' : 'success'" size="sm"><XhTagLabel>
                {{ profile?.isLocked ? t('component.profile.security.value_locked') : t('component.profile.security.value_normal') }}
              </XhTagLabel></XhTagRoot>
            </span>
          </div>
          <div v-if="profile?.isLocked && profile?.lockoutEndTime" class="pf-info-card">
            <span class="pf-info-card__label">{{ t('component.profile.security.label_lock_end') }}</span>
            <span class="pf-info-card__value">{{ formatDate(profile.lockoutEndTime) }}</span>
          </div>
          <div class="pf-info-card">
            <span class="pf-info-card__label">{{ t('component.profile.security.label_failed_logins') }}</span>
            <span class="pf-info-card__value" :style="(profile?.failedLoginAttempts ?? 0) > 0 ? 'color:var(--xh-color-warning-500)' : ''">
              {{ t('component.profile.security.failed_logins_count', { count: profile?.failedLoginAttempts ?? 0 }) }}
            </span>
          </div>
          <div v-if="profile?.lastFailedLoginTime" class="pf-info-card">
            <span class="pf-info-card__label">{{ t('component.profile.security.label_last_failed_login') }}</span>
            <span class="pf-info-card__value">{{ formatDate(profile.lastFailedLoginTime) }}</span>
          </div>
          <div class="pf-info-card">
            <span class="pf-info-card__label">{{ t('component.profile.security.label_last_password_change') }}</span>
            <span class="pf-info-card__value">{{ profile?.lastPasswordChangeTime ? formatDate(profile.lastPasswordChangeTime) : '—' }}</span>
          </div>
          <div class="pf-info-card">
            <span class="pf-info-card__label">{{ t('component.profile.security.label_last_username_change') }}</span>
            <span class="pf-info-card__value">{{ profile?.lastUserNameChangeTime ? formatDate(profile.lastUserNameChangeTime) : '—' }}</span>
          </div>
        </div>
      </div>
    </section>

    <!-- 账号管理：停用与注销账号 -->
    <section class="pf-section">
      <div class="pf-section__head">
        <div class="pf-section__heading">
          <div class="pf-section__title">
            <Icon icon="lucide:user-cog" width="16" />
            <span>{{ t('component.profile.security.section_account_mgmt') }}</span>
          </div>
          <div class="pf-section__desc">
            {{ t('component.profile.security.section_account_mgmt_desc') }}
          </div>
        </div>
      </div>
      <div class="pf-section__body">
        <div class="pf-list">
          <div class="pf-list-item">
            <div class="pf-list-icon">
              <Icon icon="lucide:user-x" width="16" />
            </div>
            <div class="pf-list-body">
              <div class="pf-list-title">
                {{ t('component.profile.security.deactivate_title') }}
              </div>
              <div class="pf-list-desc">
                {{ t('component.profile.security.deactivate_desc') }}
              </div>
            </div>
            <XhButton variant="subtle" size="sm" tone="warning" @click="handleDeactivateAccount">
              {{ t('component.profile.security.btn_deactivate') }}
            </XhButton>
          </div>
          <div class="pf-list-item">
            <div class="pf-list-icon pf-list-icon--danger">
              <Icon icon="lucide:trash-2" width="16" />
            </div>
            <div class="pf-list-body">
              <div class="pf-list-title" style="color: var(--xh-fg-danger)">
                {{ t('component.profile.security.delete_title') }}
              </div>
              <div class="pf-list-desc">
                {{ t('component.profile.security.delete_desc') }}
              </div>
            </div>
            <XhButton variant="subtle" size="sm" tone="danger" @click="handleDeleteAccount">
              {{ t('component.profile.security.btn_delete') }}
            </XhButton>
          </div>
        </div>
      </div>
    </section>

    <!-- 停用 / 注销账号：凭当前密码确认 -->
    <XEditModal
      :show="accountAction !== null"
      :title="accountAction === 'delete' ? t('component.profile.security.delete_title') : t('component.profile.security.deactivate_title')"
      :save-text="accountAction === 'delete' ? t('component.profile.security.confirm_delete') : t('component.profile.security.confirm_deactivate')"
      :save-tone="accountAction === 'delete' ? 'danger' : undefined"
      :loading="accountActionLoading"
      :form-id="accountFormId"
      @update:show="(show: boolean) => !show && (accountAction = null)"
    >
      <XhFormRoot :id="accountFormId" class="xh-edit-form-grid" novalidate @submit="submitAccountAction">
        <p class="xh-span-2 text-caption text-fg-muted">
          {{ accountAction === 'delete' ? t('component.profile.security.delete_content') : t('component.profile.security.deactivate_content') }}
        </p>
        <XhFieldRoot class="xh-span-2" required :invalid="accountErrors.invalid('password')">
          <XhFieldLabel>{{ t('component.profile.passkeys.password_label') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="accountPassword" name="currentPassword" type="password" autocomplete="current-password" :placeholder="t('component.profile.security.current_password_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ accountErrors.error('password') }}</XhFieldErrorText>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>
  </div>
</template>

<style src="./profile-shared.css" />

<style scoped>
/* 两步验证：每种方式独立描边盒（GitHub 式，无底色） */
.pf-2fa-method {
  gap: var(--xh-space-3);
  padding: var(--xh-space-4);
  margin-bottom: 10px;
  border: 1px solid color-mix(in srgb, var(--xh-border-default) 70%, transparent);
  border-radius: var(--xh-shape-control);
  background: transparent;
  transition:
    background var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    border-color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.pf-2fa-icon {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 38px;
  height: 38px;
  flex-shrink: 0;
  border-radius: var(--xh-shape-sheet);
  background: var(--xh-bg-subtle);
  color: var(--xh-fg-muted);
  transition:
    background var(--xh-motion-duration-enter) var(--xh-motion-ease-enter),
    color var(--xh-motion-duration-enter) var(--xh-motion-ease-enter);
}

.pf-2fa-method.is-on {
  border-color: color-mix(in srgb, var(--xh-fg-brand) 45%, transparent);
  background: color-mix(in srgb, var(--xh-fg-brand) 4%, transparent);
}

.pf-2fa-method.is-on .pf-2fa-icon {
  background: color-mix(in srgb, var(--xh-fg-brand) 14%, transparent);
  color: var(--xh-fg-brand);
}

/* 覆盖 .pf-setting-row 的底边线与首尾 padding 特例 */
.pf-2fa-method,
.pf-2fa-method:first-child,
.pf-2fa-method:last-child {
  padding-top: var(--xh-space-4);
  padding-bottom: var(--xh-space-4);
}

.pf-2fa-method:last-child {
  margin-bottom: 0;
}

.pf-2fa-method:hover {
  background: color-mix(in srgb, var(--xh-bg-subtle) 42%, transparent);
}

/* 修改密码 */
.pf-pwd {
  display: grid;
  grid-template-columns: 1fr;
  align-items: start;
}

.pf-pwd__form {
  display: flex;
  flex-direction: column;
  max-width: none;
}

.pf-pwd__submit {
  align-self: flex-start;
  margin-top: 4px;
}

.pf-2fa-setup {
  display: flex;
  gap: var(--xh-space-4);
  align-items: flex-start;
}

.pf-2fa-qr {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--xh-space-1_5);
  padding: var(--xh-space-4);
  border-radius: var(--xh-shape-control);
  /* 二维码功能性白底，非主题色 */
  background: #fff;
  border: 1px solid var(--xh-border-default);
  flex-shrink: 0;
  width: fit-content;
}

.pf-2fa-manual {
  flex: 1;
  min-width: 0;
}

.pf-secret-row {
  display: flex;
  align-items: center;
  gap: var(--xh-space-1_5);
  margin-top: 6px;
}

.pf-secret {
  flex: 1;
  word-break: break-all;
  padding: var(--xh-space-1_5) var(--xh-space-2_5);
  border-radius: var(--xh-shape-control);
  background: var(--xh-bg-subtle);
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-xs);
}

.pf-otp-row {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: var(--xh-space-2);
}

@media (max-width: 900px) {
  .pf-2fa-setup {
    flex-direction: column;
  }

  .pf-pwd {
    gap: var(--xh-space-4);
  }
}

/* 刚生成的恢复码独占一行铺在设置行下方：两列排开，等宽字便于抄写 */
.pf-recovery-alert {
  flex-basis: 100%;
}

.pf-recovery-codes {
  display: grid;
  grid-template-columns: repeat(2, max-content);
  gap: var(--xh-space-1_5) var(--xh-space-6);
  margin: 0;
  padding: 0;
  list-style: none;
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-font-size-sm);
  color: var(--xh-fg-default);
  user-select: all;
}

.pf-recovery-actions {
  display: flex;
  flex-wrap: wrap;
  gap: var(--xh-space-2);
  margin-block-start: var(--xh-space-3);
}
</style>
