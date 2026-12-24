<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { LoginIpAllowList } from '~/types'
import { XhAlertContent, XhAlertDescription, XhAlertIndicator, XhAlertRoot, XhButton, XhButtonIndicator, XhButtonLabel, XhButtonPrefix, XhFieldControl, XhFieldErrorText, XhFieldRoot } from '@xihan-ui/vue'
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { XInput } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { Icon } from '~/iconify'
import { useAppContext } from '~/stores'
import { errorText, IP_ALLOW_LIST_MAX, ipAllowListFromText, ipAllowListProblem } from '~/utils'

/**
 * 账号安全里的登录 IP 白名单：一行一条，留空即不限
 *
 * 名单取到了才出现，取不到时不给编辑，免得把看不到的名单保存成空的；
 * 保存立即生效，后端要求名单含当前地址，所以给出当前 IP 并能一键加入
 */
defineOptions({ name: 'ProfileLoginIps' })

const { apis } = useAppContext()
const { t } = useI18n()

/** 后端的名单；还没取到为空 */
const settings = ref<LoginIpAllowList | null>(null)
const text = ref('')
const saving = ref(false)

const entries = computed(() => ipAllowListFromText(text.value))
const errors = useFieldErrors({
  validate: () => ({
    ipAllowList: ipAllowListProblem(t, entries.value, IP_ALLOW_LIST_MAX),
  }),
})
/** 当前 IP 能不能一键加入：认不出地址或已经在名单里就不给按钮 */
const canAddCurrent = computed(() => Boolean(settings.value?.currentIp) && !entries.value.includes(settings.value!.currentIp!))

/** 换上后端给的名单，一行一条填进文本框 */
function apply(next: LoginIpAllowList) {
  settings.value = next
  text.value = next.ipAllowList.join('\n')
}

onMounted(async () => {
  try {
    apply(await apis.getLoginIpAllowListApi())
  }
  catch (error: unknown) {
    toast.danger(errorText(error) || t('component.profile.login_ips.err_load_failed'))
  }
})

/** 把当前 IP 加在名单最后 */
function addCurrent() {
  text.value = [...entries.value, settings.value!.currentIp!].join('\n')
}

/** 保存名单，以后端规整后的为准 */
async function save() {
  // 写错的报在输入框下方，不发请求
  if (!errors.check())
    return
  saving.value = true
  try {
    apply(await apis.saveLoginIpAllowListApi(entries.value))
    toast.success(t('component.profile.login_ips.msg_saved'))
  }
  catch (error: unknown) {
    toast.danger(errorText(error) || t('component.profile.login_ips.err_save_failed'))
  }
  finally {
    saving.value = false
  }
}
</script>

<template>
  <section v-if="settings" class="pf-section" data-testid="login-ips">
    <div class="pf-section__head">
      <div class="pf-section__heading">
        <div class="pf-section__title">
          <Icon icon="lucide:map-pin" width="16" />
          <span>{{ t('component.profile.login_ips.section_title') }}</span>
        </div>
        <div class="pf-section__desc">
          {{ t('component.profile.login_ips.section_desc') }}
        </div>
      </div>
    </div>
    <div class="pf-section__body">
      <XhAlertRoot v-if="!settings.enabled" tone="warning" class="mb-3">
        <XhAlertIndicator>
          <Icon icon="lucide:triangle-alert" width="16" height="16" />
        </XhAlertIndicator>
        <XhAlertContent>
          <XhAlertDescription>{{ t('component.profile.login_ips.disabled_hint') }}</XhAlertDescription>
        </XhAlertContent>
      </XhAlertRoot>
      <div class="pf-setting-list">
        <div class="pf-setting-row pf-setting-row--block">
          <div class="pf-setting-row__main">
            <div class="pf-setting-row__label">
              {{ settings.currentIp ? t('component.profile.login_ips.current_ip', { ip: settings.currentIp }) : t('component.profile.login_ips.current_ip_unknown') }}
            </div>
            <div class="pf-setting-row__desc">
              {{ t('component.profile.login_ips.field_desc', { max: IP_ALLOW_LIST_MAX }) }}
            </div>
          </div>
          <XhFieldRoot :invalid="errors.invalid('ipAllowList')" @focusout="errors.reveal('ipAllowList')">
            <XhFieldControl>
              <XInput
                v-model:value="text"
                name="ipAllowList"
                type="textarea"
                placeholder="192.168.1.1&#10;10.0.0.0/24"
                :autosize="{ minRows: 3, maxRows: 8 }"
                :aria-label="t('component.profile.login_ips.section_title')"
              />
            </XhFieldControl>
            <XhFieldErrorText>{{ errors.error('ipAllowList') }}</XhFieldErrorText>
          </XhFieldRoot>
        </div>
      </div>
    </div>
    <div class="pf-section__actions">
      <XhButton v-if="canAddCurrent" variant="subtle" size="sm" @click="addCurrent">
        <XhButtonPrefix><Icon icon="lucide:plus" /></XhButtonPrefix>
        <XhButtonLabel>{{ t('component.profile.login_ips.btn_add_current') }}</XhButtonLabel>
      </XhButton>
      <XhButton variant="subtle" tone="brand" size="sm" :loading="saving" @click="save">
        <XhButtonIndicator />
        <XhButtonLabel>{{ t('common.actions.save') }}</XhButtonLabel>
      </XhButton>
    </div>
  </section>
</template>
