<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { ImageCropSource } from '~/components'
import type { UserProfile } from '~/types'
import { XhButton, XhButtonIndicator, XhButtonLabel, XhButtonPrefix, XhDialogBody, XhDialogCloseTrigger, XhDialogContent, XhDialogHeader, XhDialogRoot, XhDialogTitle, XhFieldControl, XhFieldErrorText, XhFieldLabel, XhFieldRoot, XhFlex, XhFormRoot, XhPinInputInput, XhPinInputRoot, XhTagLabel, XhTagRoot } from '@xihan-ui/vue'
import { computed, nextTick, onBeforeUnmount, ref, shallowRef, useId, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { loadImageCropSource, releaseImageCropSource, XDatePicker, XEditModal, XHelpTip, XImageCropDialog, XInput, XSelect, XUserAvatar } from '~/components'
import { dialog, toast, useFieldErrors } from '~/composables'
import { islandStart } from '~/composables/useDynamicIsland'
import { LOCALE_OPTIONS } from '~/constants'
import { Icon } from '~/iconify'
import { useAppContext, useUserStore } from '~/stores'
import { errorText } from '~/utils'
import CodeCountdown from '../shared/CodeCountdown.vue'
import { OTP_CODE_LENGTH } from '../shared/pin-code'

/**
 * 个人资料页签：头像、用户名、显示名、邮箱与手机，以及个人信息
 *
 * 头像、用户名和邮箱与手机的验证、换绑各自当场生效，不随资料表单保存；每样改完都经 saved 让个人中心重取资料
 */
defineOptions({ name: 'ProfileTabInfo' })

const props = defineProps<{ profile: UserProfile | null }>()
const emit = defineEmits<{ saved: [] }>()

const { t } = useI18n()
const userStore = useUserStore()
const { apis } = useAppContext()

// ==================== 用户名修改 ====================

/** 用户名的格式，与后端同一口径：小写字母开头，3–64 位小写字母、数字与 . _ - */
const USER_NAME_PATTERN = /^[a-z][a-z0-9._-]{2,63}$/

const usernameFormId = useId()
const usernameOpen = ref(false)
const usernameChangeLoading = ref(false)
const usernameForm = ref({ userName: '', password: '' })
const usernameErrors = useFieldErrors({
  validate: () => {
    const userName = usernameForm.value.userName.trim()
    return {
      userName: !userName
        ? t('component.profile.info.msg_username_required')
        : !USER_NAME_PATTERN.test(userName) && t('page.auth.username_rule'),
      password: !usernameForm.value.password && t('component.profile.info.msg_password_required'),
    }
  },
  root: usernameFormId,
})

const usernameHint = computed(() => {
  if (!props.profile)
    return ''
  if (props.profile.isSystemAccount)
    return t('component.profile.system_account_immutable')
  if (props.profile.lastUserNameChangeTime && !props.profile.canChangeUserName) {
    const next = new Date(props.profile.lastUserNameChangeTime)
    next.setDate(next.getDate() + 90)
    const remaining = Math.ceil((next.getTime() - Date.now()) / (1000 * 60 * 60 * 24))
    return t('component.profile.info.username_change_cooldown', { days: remaining })
  }
  return ''
})

/** 弹窗里问两个值：新用户名（先填现在的）与当前密码 */
function handleChangeUserName() {
  usernameForm.value = { userName: props.profile?.userName ?? '', password: '' }
  usernameErrors.clear()
  usernameOpen.value = true
}

/** 没填或格式不对的挂在字段下方；被拒提示后端文案，弹窗留着让用户改 */
async function submitUserName() {
  if (!usernameErrors.check())
    return
  usernameChangeLoading.value = true
  try {
    // 改好后壳层把会话里的用户换成回来的那份（顶栏与侧栏的 @用户名 随之刷新）
    await apis.changeUserNameApi({
      userName: usernameForm.value.userName.trim(),
      password: usernameForm.value.password,
    })
    toast.success(t('component.profile.info.msg_username_updated'))
    usernameOpen.value = false
    emit('saved')
  }
  catch (e: unknown) {
    toast.danger(errorText(e) || t('component.profile.info.err_username_update_failed'))
  }
  finally {
    usernameChangeLoading.value = false
  }
}

// ==================== 表单 ====================

const profileSaving = ref(false)

const profileForm = ref({
  nickName: '',
  realName: '',
  gender: 0 as number,
  birthday: null as null | number,
  country: '',
  /** 收消息用的语言，没选为空（用界面语言） */
  language: null as null | string,
  remark: '',
})
/** 页签根元素：资料校验不过时聚焦里面第一个出错的控件 */
const tabRoot = ref<HTMLElement | null>(null)
const profileErrors = useFieldErrors({
  validate: () => ({
    nickName: !profileForm.value.nickName.trim() && t('common.messages.field_required', {
      field: t('component.profile.info.field_display_name'),
    }),
  }),
  root: tabRoot,
})

const genderOptions = computed(() => [
  {
    label: t('component.profile.info.gender_unset'),
    value: 0,
  },
  {
    label: t('common.gender.male'),
    value: 1,
  },
  {
    label: t('common.gender.female'),
    value: 2,
  },
])

// ==================== 头像上传 / 删除 ====================
// 头像端点上传即换成本人的头像并回收旧的，去掉头像走 removeAvatarApi（profile.remove-avatar），资料保存不带头像
// 会话里的用户由壳层换成后端回的那份（userStore 是会话的投影，顶栏与侧栏头像随之刷新），这里只重拉资料
// 选好图片先进裁剪弹窗，传上去的是裁好的正方形；格式与大小仍按选中的原图认

const AVATAR_MAX_SIZE = 2 * 1024 * 1024 // 2MB
const AVATAR_ACCEPT = ['image/jpeg', 'image/png']
/** 裁出的头像边长上限：够各处显示用，文件也远小于上传上限 */
const AVATAR_OUTPUT_SIZE = 512

const avatarInputRef = ref<HTMLInputElement | null>(null)
const avatarUploading = ref(false)
const avatarRemoving = ref(false)
/** 待裁剪的图片；有值即裁剪弹窗开着 */
const avatarCropSource = shallowRef<ImageCropSource | null>(null)

/** 头像原始值（fileId），用于按钮禁用判断与显示 */
const currentAvatar = computed(() => props.profile?.avatar || userStore.avatar)

/** 「上传头像」按钮代点藏起来的文件输入框 */
function triggerAvatarUpload() {
  avatarInputRef.value?.click()
}

/** 选好图片：格式与大小过了才打开裁剪弹窗 */
async function handleAvatarChange(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  // 清空 input，保证再次选择同一文件也能触发 change
  input.value = ''
  // 在系统的选择框里点了取消
  if (!file) {
    return
  }
  if (!AVATAR_ACCEPT.includes(file.type)) {
    toast.warning(t('component.profile.info.warn_avatar_format'))
    return
  }
  if (file.size > AVATAR_MAX_SIZE) {
    toast.warning(t('component.profile.info.warn_avatar_size', { size: AVATAR_MAX_SIZE / 1024 / 1024 }))
    return
  }
  // 读出图片即打开裁剪弹窗；文件坏了、解不开图就提示换一张
  try {
    avatarCropSource.value = await loadImageCropSource(file)
  }
  catch {
    toast.warning(t('component.image_crop.unreadable'))
  }
}

/** 关掉裁剪弹窗，并释放待裁图片占的资源；页签卸载时也走这里 */
function closeAvatarCrop() {
  if (avatarCropSource.value)
    releaseImageCropSource(avatarCropSource.value)
  avatarCropSource.value = null
}

onBeforeUnmount(closeAvatarCrop)

/** 上传裁好的头像，进度走灵动岛；成功才关裁剪弹窗 */
async function uploadCroppedAvatar(file: File) {
  avatarUploading.value = true
  // 灵动岛实时进度（确定性进度条）
  const task = islandStart('avatar-upload', t('island.avatar.uploading'), { icon: 'lucide:image-up', progress: 0 })
  try {
    // 上传即换好（后端按文件头再认一次格式与大小），返回的 fileId 已在会话里，显示时再换签名地址
    await apis.uploadAvatarApi(file, percent => task.setProgress(percent))
    emit('saved')
    task.success(t('island.avatar.updated'))
    closeAvatarCrop()
  }
  catch (e: unknown) {
    // 弹窗留着：裁切框还在，改一改或直接再传一次
    task.error(errorText(e) || t('island.avatar.upload_failed'))
  }
  finally {
    avatarUploading.value = false
  }
}

/** 去掉头像，换回缺省的；先确认再做 */
function handleAvatarRemove() {
  if (!currentAvatar.value) {
    toast.warning(t('component.profile.info.warn_no_avatar_to_remove'))
    return
  }
  void dialog.confirm({
    badge: 'warning',
    tone: 'danger',
    title: t('component.profile.info.remove_avatar_title'),
    content: t('component.profile.info.remove_avatar_content'),
    okText: t('component.profile.info.confirm_remove'),
    cancelText: t('common.actions.cancel'),
    // 失败返回 false，确认框留着可以再试
    onOk: async () => {
      avatarRemoving.value = true
      try {
        await apis.removeAvatarApi()
        emit('saved')
        toast.success(t('component.profile.info.msg_avatar_removed'))
      }
      catch (e: unknown) {
        toast.danger(errorText(e) || t('component.profile.info.err_avatar_remove_failed'))
        return false
      }
      finally {
        avatarRemoving.value = false
      }
    },
  })
}

/** 用取回的资料重填表单；资料到了或点「重置」时调 */
function syncProfileForm() {
  profileErrors.clear()
  if (!props.profile)
    return
  const p = props.profile
  profileForm.value = {
    nickName: p.nickName ?? '',
    realName: p.realName ?? '',
    gender: p.gender ?? 0,
    birthday: p.birthday
      ? new Date(p.birthday).getTime()
      : null,
    country: p.country ?? '',
    language: p.language ?? null,
    remark: p.remark ?? '',
  }
}

watch(() => props.profile, syncProfileForm, { immediate: true })

/** 保存个人信息；校验不过的挂在字段下方，不发请求 */
async function saveProfile() {
  if (!profileErrors.check())
    return
  profileSaving.value = true
  try {
    // 整体覆盖（profile.update 不收头像）；显示名进顶栏由壳层刷新会话里的用户
    await apis.updateProfileApi({
      ...profileForm.value,
      birthday: profileForm.value.birthday
        ? new Date(profileForm.value.birthday).toISOString()
        : undefined,
    })
    toast.success(t('component.profile.info.msg_profile_updated'))
    emit('saved')
  }
  catch (e: unknown) {
    toast.danger(errorText(e) || t('component.profile.info.err_profile_save_failed'))
  }
  finally {
    profileSaving.value = false
  }
}

// ==================== 邮箱/手机 通用状态 ====================

type ContactTarget = 'email' | 'phone'

// 验证当前地址
const verifyLoading = ref(false)
const verifyTarget = ref<ContactTarget | null>(null)
/** 验证码的逐格值；接口要的是拼接后的串 */
const verifyCode = ref<string[]>([])
const verifyCodeStr = computed(() => verifyCode.value.join(''))
/** 重发倒计时这一轮的时长，大于 0 即正在倒计时 */
const verifyResendSeconds = ref(0)

// 换绑新地址
const changeTarget = ref<ContactTarget | null>(null)
const changeNewValue = ref('')
const changePassword = ref('')
const changeLoading = ref(false)
const changeCodeSent = ref(false)
/** 换绑验证码的逐格值；接口要的是拼接后的串 */
const changeCode = ref<string[]>([])
const changeCodeStr = computed(() => changeCode.value.join(''))
/** 重发倒计时这一轮的时长，大于 0 即正在倒计时 */
const changeResendSeconds = ref(0)
/** 邮箱的格式，与登录页同一口径 */
const EMAIL_PATTERN = /^[^\s@]+@[^\s@][^\s.@]*\.[^\s@]+$/
const changeFormId = useId()
// 换绑表单的校验：新地址必填、邮箱另看格式（手机号的格式由后端校验），当前密码必填
const changeErrors = useFieldErrors({
  validate: () => {
    const value = changeNewValue.value.trim()
    const email = changeTarget.value === 'email'
    return {
      newValue: !value
        ? (email
            ? t('component.profile.info.warn_new_email_required')
            : t('component.profile.info.warn_new_phone_required'))
        : email && !EMAIL_PATTERN.test(value) && t('page.auth.email_invalid'),
      password: !changePassword.value && t('component.profile.info.warn_password_required'),
    }
  },
  root: changeFormId,
})

// ==================== 验证当前邮箱/手机 ====================

/** 给现在的邮箱或手机发验证码，并展开填码的一行；重发也走这里 */
async function sendVerifyCode(type: ContactTarget) {
  verifyLoading.value = true
  try {
    const res = type === 'email'
      ? await apis.sendEmailVerifyCodeApi()
      : await apis.sendPhoneVerifyCodeApi()
    toast.success(type === 'email'
      ? t('component.profile.info.msg_code_sent_email')
      : t('component.profile.info.msg_code_sent_phone'))
    verifyTarget.value = type
    verifyCode.value = []
    // 先归零再赋值：这个入口在计时期间仍可点，值不变的话倒计时不会重新起跑
    verifyResendSeconds.value = 0
    await nextTick()
    verifyResendSeconds.value = Math.min(res.expiresInSeconds, 60)
  }
  catch (e: unknown) {
    toast.danger(errorText(e) || t('component.profile.info.err_code_send_failed'))
  }
  finally {
    verifyLoading.value = false
  }
}

/** 提交验证码，验证现在的邮箱或手机；成功即收起填码行 */
async function confirmVerify() {
  // 没输满时「确认」钮是禁用的
  if (verifyCodeStr.value.length < OTP_CODE_LENGTH)
    return
  verifyLoading.value = true
  try {
    if (verifyTarget.value === 'email')
      await apis.verifyEmailApi(verifyCodeStr.value)
    else
      await apis.verifyPhoneApi(verifyCodeStr.value)
    toast.success(t('component.profile.info.msg_verify_success'))
    cancelVerify()
    emit('saved')
  }
  catch (e: unknown) {
    toast.danger(errorText(e) || t('component.profile.info.err_verify_failed'))
  }
  finally {
    verifyLoading.value = false
  }
}

/** 收起填码行，清掉填了一半的码与重发倒计时 */
function cancelVerify() {
  verifyTarget.value = null
  verifyCode.value = []
  verifyResendSeconds.value = 0
}

// ==================== 换绑邮箱/手机 ====================

/** 打开换绑弹窗，从第一步（填新地址与当前密码）开始 */
function openChangeDialog(type: ContactTarget) {
  changeTarget.value = type
  changeNewValue.value = ''
  changePassword.value = ''
  changeCodeSent.value = false
  changeCode.value = []
  changeResendSeconds.value = 0
  changeErrors.clear()
}

/** 换绑第一步：凭当前密码把验证码发到新地址；第二步里的重发也走这里 */
async function sendChangeCode() {
  if (!changeErrors.check())
    return
  changeLoading.value = true
  try {
    const res = changeTarget.value === 'email'
      ? await apis.sendChangeEmailCodeApi({
          newEmail: changeNewValue.value.trim(),
          password: changePassword.value,
        })
      : await apis.sendChangePhoneCodeApi({
          newPhone: changeNewValue.value.trim(),
          password: changePassword.value,
        })
    toast.success(t('component.profile.info.msg_code_sent'))
    // 发出去了才进第二步填码；重发倒计时最长 60 秒，码的有效期更短时按有效期
    changeCodeSent.value = true
    changeCode.value = []
    changeResendSeconds.value = Math.min(res.expiresInSeconds, 60)
  }
  catch (e: unknown) {
    toast.danger(errorText(e) || t('component.profile.info.err_code_send_failed'))
  }
  finally {
    changeLoading.value = false
  }
}

/** 换绑第二步：凭验证码换成新地址，成功即关弹窗 */
async function confirmChange() {
  // 没输满时「确认」钮是禁用的
  if (changeCodeStr.value.length < OTP_CODE_LENGTH)
    return
  changeLoading.value = true
  try {
    if (changeTarget.value === 'email')
      await apis.confirmChangeEmailApi(changeCodeStr.value)
    else
      await apis.confirmChangePhoneApi(changeCodeStr.value)
    toast.success(changeTarget.value === 'email'
      ? t('component.profile.info.msg_email_updated')
      : t('component.profile.info.msg_phone_updated'))
    cancelChange()
    emit('saved')
  }
  catch (e: unknown) {
    toast.danger(errorText(e) || t('component.profile.info.err_operation_failed'))
  }
  finally {
    changeLoading.value = false
  }
}

/** 关掉换绑弹窗，清空两步填的内容 */
function cancelChange() {
  changeTarget.value = null
  changeNewValue.value = ''
  changePassword.value = ''
  changeCodeSent.value = false
  changeCode.value = []
  changeResendSeconds.value = 0
}
</script>

<template>
  <div ref="tabRoot" class="pf-tab-body">
    <!-- 账户资料：头像 + 账户标识 + 联系方式 合并为一卡 -->
    <section class="pf-section">
      <div class="pf-section__head">
        <div class="pf-section__heading">
          <div class="pf-section__title">
            <Icon icon="lucide:id-card" width="16" />
            <span>{{ t('component.profile.info.section_account_profile') }}</span>
          </div>
          <div class="pf-section__desc">
            {{ t('component.profile.info.section_account_profile_desc') }}
          </div>
        </div>
      </div>
      <div class="pf-section__body">
        <div class="pf-setting-row">
          <div class="pf-avatar-section">
            <XUserAvatar
              :size="56"
              :avatar="currentAvatar"
              :name="userStore.nickname"
            />
            <div class="pf-avatar-info">
              <div class="pf-setting-row__label">
                {{ t('component.profile.info.avatar_label') }}
              </div>
              <div class="pf-setting-row__desc">
                {{ t('component.profile.info.avatar_desc') }}
              </div>
            </div>
          </div>
          <input
            ref="avatarInputRef"
            type="file"
            accept="image/jpeg,image/png"
            style="display: none"
            @change="handleAvatarChange"
          >
          <div class="pf-setting-row__control">
            <XhButton
              variant="subtle"
              tone="brand"
              :loading="avatarUploading"
              @click="triggerAvatarUpload"
            >
              <XhButtonIndicator />
              <XhButtonLabel>{{ t('component.profile.info.btn_upload') }}</XhButtonLabel>
            </XhButton>
            <XhButton
              variant="ghost"
              :loading="avatarRemoving"
              :disabled="!currentAvatar"
              @click="handleAvatarRemove"
            >
              <XhButtonIndicator />
              <XhButtonLabel>{{ t('component.profile.info.btn_remove') }}</XhButtonLabel>
            </XhButton>
          </div>
        </div>

        <!-- 账户标识 + 联系方式 两列 -->
        <div class="pf-cols-2">
          <div class="pf-subgroup">
            <div class="pf-subgroup__title">
              {{ t('component.profile.info.subgroup_account_id') }}
            </div>
            <div class="pf-setting-list">
              <!-- 用户名 -->
              <div class="pf-setting-row">
                <div class="pf-setting-row__main">
                  <div class="pf-setting-row__label">
                    {{ t('component.profile.info.field_username') }}
                    <XhTagRoot v-if="profile?.isSystemAccount" variant="subtle" tone="info" size="sm">
                      <XhTagLabel>
                        {{ t('component.profile.info.tag_system_account') }}
                      </XhTagLabel>
                    </XhTagRoot>
                    <XhTagRoot v-else-if="!profile?.canChangeUserName && usernameHint" variant="subtle" tone="warning" size="sm">
                      <XhTagLabel>
                        {{ usernameHint }}
                      </XhTagLabel>
                    </XhTagRoot>
                  </div>
                  <div class="pf-setting-row__desc">
                    @{{ profile?.userName || '---' }}
                  </div>
                </div>
                <div class="pf-setting-row__control">
                  <XhButton
                    v-if="profile?.canChangeUserName"
                    variant="subtle"
                    size="sm"
                    tone="brand"
                    :loading="usernameChangeLoading"
                    @click="handleChangeUserName"
                  >
                    <XhButtonIndicator />
                    <XhButtonLabel>{{ t('component.profile.info.btn_modify') }}</XhButtonLabel>
                  </XhButton>
                </div>
              </div>

              <!-- 显示名称（必填，1–64 字） -->
              <div class="pf-setting-row">
                <div class="pf-setting-row__main">
                  <div class="pf-setting-row__label">
                    {{ t('component.profile.info.field_display_name') }}
                  </div>
                  <div class="pf-setting-row__desc">
                    {{ t('component.profile.info.field_display_name_desc') }}
                  </div>
                </div>
                <div class="pf-setting-row__control">
                  <XhFieldRoot class="pf-field" required :invalid="profileErrors.invalid('nickName')">
                    <XhFieldControl>
                      <XInput v-model:value="profileForm.nickName" :placeholder="t('component.profile.info.nickname_placeholder')" :max-length="64" :aria-label="t('component.profile.info.field_display_name')" />
                    </XhFieldControl>
                    <XhFieldErrorText>{{ profileErrors.error('nickName') }}</XhFieldErrorText>
                  </XhFieldRoot>
                </div>
              </div>
            </div>
          </div>

          <div class="pf-subgroup">
            <div class="pf-subgroup__title">
              {{ t('component.profile.info.subgroup_contact') }}
            </div>
            <div class="pf-setting-list">
              <!-- 电子邮箱 -->
              <div class="pf-setting-row pf-setting-row--wrap">
                <div class="pf-setting-row__main">
                  <div class="pf-setting-row__label">
                    {{ t('component.profile.info.field_email') }}
                    <XhTagRoot v-if="profile?.emailVerified" variant="subtle" tone="success" size="sm">
                      <XhTagLabel>
                        {{ t('component.profile.info.tag_verified') }}
                      </XhTagLabel>
                    </XhTagRoot>
                    <XhTagRoot v-else-if="profile?.email" variant="subtle" tone="warning" size="sm">
                      <XhTagLabel>
                        {{ t('component.profile.info.tag_unverified') }}
                      </XhTagLabel>
                    </XhTagRoot>
                  </div>
                  <div class="pf-setting-row__desc">
                    {{ profile?.email || t('component.profile.info.value_not_set') }}
                  </div>
                </div>
                <div class="pf-setting-row__control">
                  <XhButton variant="subtle" size="sm" tone="brand" @click="openChangeDialog('email')">
                    {{ profile?.email ? t('component.profile.info.btn_modify') : t('component.profile.info.btn_bind') }}
                  </XhButton>
                  <XhButton
                    v-if="profile?.email && !profile?.emailVerified"
                    variant="ghost"
                    :loading="verifyLoading && verifyTarget === 'email'"
                    @click="sendVerifyCode('email')"
                  >
                    <XhButtonIndicator />
                    <XhButtonLabel>{{ t('component.profile.info.btn_verify') }}</XhButtonLabel>
                  </XhButton>
                </div>
                <div v-if="verifyTarget === 'email'" class="pf-inline-form">
                  <!-- 输满不自动提交：旁边还有重发与取消，交给「确认」钮 -->
                  <XhPinInputRoot v-model:value="verifyCode" :length="OTP_CODE_LENGTH" type="numeric" otp>
                    <!-- 格间距长在格子自己身上，这层包裹只负责排成一行 -->
                    <div style="display: flex">
                      <XhPinInputInput v-for="i in OTP_CODE_LENGTH" :key="i" :index="i - 1" />
                    </div>
                  </XhPinInputRoot>
                  <XhButton variant="subtle" tone="brand" :loading="verifyLoading" :disabled="verifyCodeStr.length < OTP_CODE_LENGTH" @click="confirmVerify">
                    <XhButtonIndicator />
                    <XhButtonLabel>{{ t('common.actions.confirm') }}</XhButtonLabel>
                  </XhButton>
                  <XhButton variant="subtle" :disabled="verifyResendSeconds > 0" @click="sendVerifyCode('email')">
                    <CodeCountdown v-if="verifyResendSeconds > 0" :seconds="verifyResendSeconds" @finish="verifyResendSeconds = 0" />
                    <template v-else>
                      {{ t('common.actions.resend') }}
                    </template>
                  </XhButton>
                  <XhButton variant="ghost" @click="cancelVerify">
                    {{ t('common.actions.cancel') }}
                  </XhButton>
                </div>
              </div>

              <!-- 手机号码 -->
              <div class="pf-setting-row pf-setting-row--wrap">
                <div class="pf-setting-row__main">
                  <div class="pf-setting-row__label">
                    {{ t('component.profile.info.field_phone') }}
                    <XhTagRoot v-if="profile?.phoneVerified" variant="subtle" tone="success" size="sm">
                      <XhTagLabel>
                        {{ t('component.profile.info.tag_verified') }}
                      </XhTagLabel>
                    </XhTagRoot>
                    <XhTagRoot v-else-if="profile?.phone" variant="subtle" tone="warning" size="sm">
                      <XhTagLabel>
                        {{ t('component.profile.info.tag_unverified') }}
                      </XhTagLabel>
                    </XhTagRoot>
                  </div>
                  <div class="pf-setting-row__desc">
                    {{ profile?.phone || t('component.profile.info.value_not_set') }}
                  </div>
                </div>
                <div class="pf-setting-row__control">
                  <XhButton variant="subtle" size="sm" tone="brand" @click="openChangeDialog('phone')">
                    {{ profile?.phone ? t('component.profile.info.btn_modify') : t('component.profile.info.btn_bind') }}
                  </XhButton>
                  <XhButton
                    v-if="profile?.phone && !profile?.phoneVerified"
                    variant="ghost"
                    :loading="verifyLoading && verifyTarget === 'phone'"
                    @click="sendVerifyCode('phone')"
                  >
                    <XhButtonIndicator />
                    <XhButtonLabel>{{ t('component.profile.info.btn_verify') }}</XhButtonLabel>
                  </XhButton>
                </div>
                <div v-if="verifyTarget === 'phone'" class="pf-inline-form">
                  <!-- 输满不自动提交：旁边还有重发与取消，交给「确认」钮 -->
                  <XhPinInputRoot v-model:value="verifyCode" :length="OTP_CODE_LENGTH" type="numeric" otp>
                    <!-- 格间距长在格子自己身上，这层包裹只负责排成一行 -->
                    <div style="display: flex">
                      <XhPinInputInput v-for="i in OTP_CODE_LENGTH" :key="i" :index="i - 1" />
                    </div>
                  </XhPinInputRoot>
                  <XhButton variant="subtle" tone="brand" :loading="verifyLoading" :disabled="verifyCodeStr.length < OTP_CODE_LENGTH" @click="confirmVerify">
                    <XhButtonIndicator />
                    <XhButtonLabel>{{ t('common.actions.confirm') }}</XhButtonLabel>
                  </XhButton>
                  <XhButton variant="subtle" :disabled="verifyResendSeconds > 0" @click="sendVerifyCode('phone')">
                    <CodeCountdown v-if="verifyResendSeconds > 0" :seconds="verifyResendSeconds" @finish="verifyResendSeconds = 0" />
                    <template v-else>
                      {{ t('common.actions.resend') }}
                    </template>
                  </XhButton>
                  <XhButton variant="ghost" @click="cancelVerify">
                    {{ t('common.actions.cancel') }}
                  </XhButton>
                </div>
              </div>
            </div>
          </div>
        </div>
      </div>
    </section>

    <!-- 个人信息（长度上限与 profile.update 一致：真实姓名、国家或地区 50，简介 500） -->
    <section class="pf-section">
      <div class="pf-section__head">
        <div class="pf-section__heading">
          <div class="pf-section__title">
            <Icon icon="lucide:contact" width="16" />
            <span>{{ t('component.profile.info.section_personal_info') }}</span>
          </div>
        </div>
      </div>
      <div class="pf-section__body">
        <div class="pf-field-grid">
          <div class="pf-field-card">
            <span class="pf-field-card__label">{{ t('component.profile.info.field_real_name') }}</span>
            <XInput v-model:value="profileForm.realName" :placeholder="t('component.profile.info.real_name_placeholder')" :max-length="50" :aria-label="t('component.profile.info.field_real_name')" />
          </div>
          <div class="pf-field-card">
            <span class="pf-field-card__label">{{ t('component.profile.info.field_birthday') }}</span>
            <XDatePicker
              v-model:value="profileForm.birthday"
              :aria-label="t('component.profile.info.field_birthday')"
              clearable
              :max="Date.now()"
              style="width: 100%"
            />
          </div>
          <div class="pf-field-card">
            <span class="pf-field-card__label">{{ t('component.profile.info.field_gender') }}</span>
            <XSelect v-model:value="profileForm.gender" :options="genderOptions" :aria-label="t('component.profile.info.field_gender')" />
          </div>
          <div class="pf-field-card">
            <span class="pf-field-card__label">{{ t('component.profile.info.field_country') }}</span>
            <XInput v-model:value="profileForm.country" :placeholder="t('component.profile.info.country_placeholder')" :max-length="50" :aria-label="t('component.profile.info.field_country')" />
          </div>
          <div class="pf-field-card">
            <span class="pf-field-card__label flex items-center gap-1">
              {{ t('component.profile.info.field_language') }}
              <XHelpTip :content="t('component.profile.info.language_hint')" />
            </span>
            <XSelect v-model:value="profileForm.language" clearable :options="LOCALE_OPTIONS" :placeholder="t('component.profile.info.language_placeholder')" :aria-label="t('component.profile.info.field_language')" />
          </div>
          <div class="pf-field-card pf-field-card--block">
            <span class="pf-field-card__label">{{ t('component.profile.info.field_bio') }}</span>
            <XInput
              v-model:value="profileForm.remark"
              type="textarea"
              :placeholder="t('component.profile.info.bio_placeholder')"
              :autosize="{ minRows: 3, maxRows: 6 }"
              :max-length="500"
              show-count
              :aria-label="t('component.profile.info.field_bio')"
            />
          </div>
        </div>
      </div>
      <div class="pf-section__actions">
        <XhButton variant="subtle" @click="syncProfileForm">
          {{ t('common.actions.cancel') }}
        </XhButton>
        <XhButton variant="subtle" tone="brand" :loading="profileSaving" @click="saveProfile">
          <XhButtonIndicator />
          <XhButtonPrefix><Icon icon="lucide:save" /></XhButtonPrefix>
          <XhButtonLabel>{{ t('component.profile.info.btn_save_changes') }}</XhButtonLabel>
        </XhButton>
      </div>
    </section>

    <!-- 头像裁剪：确认后才上传，上传中关不掉，传完或取消才收起 -->
    <XImageCropDialog
      :source="avatarCropSource"
      :title="t('component.profile.info.crop_avatar_title')"
      :confirm-text="t('component.profile.info.btn_upload')"
      :loading="avatarUploading"
      :aspect-ratio="1"
      shape="round"
      :max-width="AVATAR_OUTPUT_SIZE"
      @confirm="uploadCroppedAvatar"
      @cancel="closeAvatarCrop"
    />

    <!-- 换绑对话框（邮箱/手机共用）：模态对话框管焦点圈定、Escape 与遮罩点击，关闭一律走 cancelChange 清掉草稿 -->
    <XhDialogRoot
      :open="changeTarget !== null"
      size="sm"
      @update:open="(open: boolean) => !open && cancelChange()"
    >
      <XhDialogContent>
        <XhDialogHeader>
          <XhDialogTitle>{{ changeTarget === 'email' ? t('component.profile.info.change_email_title') : t('component.profile.info.change_phone_title') }}</XhDialogTitle>
        </XhDialogHeader>
        <XhDialogCloseTrigger />
        <XhDialogBody>
          <div :id="changeFormId" class="pf-change-body">
            <template v-if="!changeCodeSent">
              <XhFieldRoot required :invalid="changeErrors.invalid('newValue')">
                <!-- 两个字段靠占位文案表意，标签只留给读屏 -->
                <XhFieldLabel class="sr-only">
                  {{ changeTarget === 'email' ? t('component.profile.info.new_email_placeholder') : t('component.profile.info.new_phone_placeholder') }}
                </XhFieldLabel>
                <XhFieldControl>
                  <XInput
                    v-model:value="changeNewValue"
                    :placeholder="changeTarget === 'email' ? t('component.profile.info.new_email_placeholder') : t('component.profile.info.new_phone_placeholder')"
                  />
                </XhFieldControl>
                <XhFieldErrorText>{{ changeErrors.error('newValue') }}</XhFieldErrorText>
              </XhFieldRoot>
              <XhFieldRoot required :invalid="changeErrors.invalid('password')">
                <XhFieldLabel class="sr-only">
                  {{ t('component.profile.info.current_password_placeholder') }}
                </XhFieldLabel>
                <XhFieldControl>
                  <XInput
                    v-model:value="changePassword"
                    type="password"
                    autocomplete="current-password"
                    :placeholder="t('component.profile.info.current_password_placeholder')"
                  />
                </XhFieldControl>
                <XhFieldErrorText>{{ changeErrors.error('password') }}</XhFieldErrorText>
              </XhFieldRoot>
              <XhButton variant="solid" tone="brand" full-width :loading="changeLoading" @click="sendChangeCode">
                <XhButtonIndicator />
                <XhButtonLabel>{{ t('component.profile.info.send_code') }}</XhButtonLabel>
              </XhButton>
            </template>
            <template v-else>
              <p class="pf-change-hint">
                {{ t('component.profile.info.code_sent_to') }} <strong>{{ changeNewValue }}</strong>
              </p>
              <!-- 输满不自动提交：换绑是敏感操作，交给「确认」钮 -->
              <XhPinInputRoot v-model:value="changeCode" :length="OTP_CODE_LENGTH" type="numeric" otp>
                <!-- 格间距长在格子自己身上，这层包裹只负责排成一行 -->
                <div style="display: flex">
                  <XhPinInputInput v-for="i in OTP_CODE_LENGTH" :key="i" :index="i - 1" />
                </div>
              </XhPinInputRoot>
              <XhFlex gap="sm">
                <XhButton variant="subtle" tone="brand" :loading="changeLoading" :disabled="changeCodeStr.length < OTP_CODE_LENGTH" @click="confirmChange">
                  <XhButtonIndicator />
                  <XhButtonLabel>{{ t('common.actions.confirm') }}</XhButtonLabel>
                </XhButton>
                <XhButton variant="subtle" :disabled="changeResendSeconds > 0" @click="sendChangeCode">
                  <CodeCountdown
                    v-if="changeResendSeconds > 0"
                    v-slot="{ seconds }"
                    :seconds="changeResendSeconds"
                    @finish="changeResendSeconds = 0"
                  >
                    {{ t('component.profile.info.resend_after', { seconds }) }}
                  </CodeCountdown>
                  <template v-else>
                    {{ t('component.profile.info.resend_now') }}
                  </template>
                </XhButton>
              </XhFlex>
            </template>
          </div>
        </XhDialogBody>
      </XhDialogContent>
    </XhDialogRoot>

    <!-- 改用户名：新用户名（先填现在的）与当前密码 -->
    <XEditModal
      v-model:show="usernameOpen"
      :title="t('component.profile.info.change_username_title')"
      :save-text="t('component.profile.info.confirm_change')"
      :loading="usernameChangeLoading"
      :form-id="usernameFormId"
    >
      <XhFormRoot :id="usernameFormId" class="xh-edit-form-grid" novalidate @submit="submitUserName">
        <p class="xh-span-2 m-0 mb-2 text-caption text-fg-muted">
          {{ t('component.profile.info.change_username_hint') }}
        </p>
        <XhFieldRoot class="xh-span-2" required :invalid="usernameErrors.invalid('userName')">
          <XhFieldLabel>{{ t('component.profile.info.field_username') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="usernameForm.userName" name="userName" autocomplete="off" :max-length="64" :placeholder="t('component.profile.info.new_username_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ usernameErrors.error('userName') }}</XhFieldErrorText>
        </XhFieldRoot>
        <XhFieldRoot class="xh-span-2" required :invalid="usernameErrors.invalid('password')">
          <XhFieldLabel>{{ t('component.profile.passkeys.password_label') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="usernameForm.password" name="currentPassword" type="password" autocomplete="current-password" :placeholder="t('component.profile.info.current_password_placeholder')" />
          </XhFieldControl>
          <XhFieldErrorText>{{ usernameErrors.error('password') }}</XhFieldErrorText>
        </XhFieldRoot>
      </XhFormRoot>
    </XEditModal>
  </div>
</template>

<style src="./profile-shared.css" />

<style scoped>
.pf-avatar-section {
  display: flex;
  align-items: center;
  gap: var(--xh-space-3);
  min-width: 0;
  flex: 1;
}

.pf-avatar-info {
  min-width: 0;
}

.pf-change-body {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.pf-change-hint {
  margin: 0;
  font-size: var(--xh-font-size-sm);
  color: var(--xh-fg-muted);
}
</style>
