<!--
  Copyright (c) 2021-Present XiHanFun and contributors.
  Licensed under the MIT License. See LICENSE in the project root for license information.
-->

<script lang="ts" setup>
import type { PluginInspection, PluginRow } from '../use-plugins'
import {
  XhAlertContent,
  XhAlertDescription,
  XhAlertIndicator,
  XhAlertRoot,
  XhButton,
  XhCheckboxGroupIndicator,
  XhCheckboxGroupItem,
  XhCheckboxGroupItemText,
  XhCheckboxGroupRoot,
  XhDescriptionsItem,
  XhDescriptionsLabel,
  XhDescriptionsRoot,
  XhDescriptionsValue,
  XhDialogBody,
  XhDialogCloseTrigger,
  XhDialogContent,
  XhDialogFooter,
  XhDialogHeader,
  XhDialogRoot,
  XhDialogTitle,
  XhFieldControl,
  XhFieldLabel,
  XhFieldRoot,
  XhFileUploadDropzone,
  XhFileUploadHiddenInput,
  XhFileUploadRoot,
  XhSeparator,
  XhStepsIndicator,
  XhStepsItem,
  XhStepsList,
  XhStepsRoot,
  XhStepsSeparator,
  XhStepsTitle,
  XhStepsTrigger,
  XhTagLabel,
  XhTagRoot,
} from '@xihan-ui/vue'
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { dialogWidthStyle, Icon, XInput } from '~/components'
import { plugins as pluginsApi } from '~/contracts'
import { uploadFile } from '~/files'
import { ApiError } from '~/request'
import { formatFileSize } from '~/utils'
import { approvedGrants, carriedOptional, grantLabel, isolationLabel, SCRIPT_GRANT, signatureLabel, signatureTone } from '../use-plugins'
import PluginContributionsView from './PluginContributionsView.vue'
import PluginUpgradeChanges from './PluginUpgradeChanges.vue'

/**
 * 插件安装向导：上传插件包、看核对报告并批准授予、装好三步，升级已装的插件也走它
 *
 * 由已装插件列表打开；核对报告列出签名、相对当前版本的变化、贡献与风险提示，必需授予一并批准、可选授予逐项勾选
 */
defineOptions({ name: 'PluginInstallWizard' })

/** 给了 upgrade 即升级这个插件：核对带上插件 ID，对照当前版本，授予预选原来批准过的可选项 */
const props = defineProps<{
  upgrade?: PluginRow | null
}>()

const emit = defineEmits<{
  saved: [plugin: PluginRow]
}>()

const show = defineModel<boolean>('show', { required: true })

const { t } = useI18n()

/** 上传 → 检查报告与批准授予 → 装好 */
type Phase = 'upload' | 'review' | 'done'

const phase = ref<Phase>('upload')
const busy = ref(false)
const problem = ref<string | null>(null)
const fileId = ref<string | null>(null)
const inspection = ref<PluginInspection | null>(null)
const chosenOptional = ref<string[]>([])
const remark = ref('')
const installed = ref<PluginRow | null>(null)

const target = computed(() => props.upgrade ?? null)
const title = computed(() => target.value
  ? t('plugins.installed.wizard.upgrade_title', { name: target.value.name })
  : t('plugins.installed.wizard.title'))
const stepIndex = computed(() => ['upload', 'review', 'done'].indexOf(phase.value))
const steps = computed(() => [
  t('plugins.installed.wizard.step_upload'),
  t('plugins.installed.wizard.step_review'),
  target.value
    ? t('plugins.installed.wizard.step_upgraded')
    : t('plugins.installed.wizard.step_done'),
])

/** 已选文件受控为空：组件只当选择器用，重选不会因数量已满被拒 */
const NO_FILES: File[] = []

// 每次打开都从第一步开始，不留上一次的文件与核对报告
watch(show, (value) => {
  if (value) {
    phase.value = 'upload'
    busy.value = false
    problem.value = null
    fileId.value = null
    inspection.value = null
    chosenOptional.value = []
    remark.value = ''
    installed.value = null
  }
})

/** 报错文案：问题详情取正文（已本地化），其余取错误消息 */
function messageOf(error: unknown): string {
  return error instanceof ApiError
    ? error.detail
    : (error as Error).message || t('common.messages.operation_failed')
}

/** 选中即上传并核对：核对不过留在这一步，给出后端的原因 */
async function onFileAccept(details: { files: File[] }) {
  const file = details.files[0]
  if (!file || busy.value)
    return
  busy.value = true
  problem.value = null
  try {
    const uploaded = await uploadFile(file, { purpose: 'Plugin' })
    // 包先传上去再交后端核对；升级时带上插件 ID，报告里才有与当前版本的对照
    const report = await pluginsApi.inspect({
      fileId: uploaded.id,
      pluginId: target.value?.id ?? null,
    })
    inspection.value = report
    fileId.value = uploaded.id
    // 升级时先勾上原来批准过的可选授予，安装从全不勾开始
    chosenOptional.value = report.upgrade
      ? carriedOptional(report.optionalGrants, report.upgrade.grants)
      : []
    phase.value = 'review'
  }
  catch (error) {
    problem.value = messageOf(error)
  }
  finally {
    busy.value = false
  }
}

/** 选的不是插件包，在这一步提示 */
function onFileReject() {
  problem.value = t('plugins.installed.wizard.file_rejected')
}

/** 按批准的授予安装或升级，成功进入最后一步并通知列表 */
async function install() {
  const report = inspection.value
  if (!report || !fileId.value)
    return
  busy.value = true
  problem.value = null
  // 必需的授予一个不少，可选的只带勾上的
  const grants = approvedGrants(report.requiredGrants, report.optionalGrants, chosenOptional.value)
  try {
    // 升级带并发戳、换掉当前版本；安装是新建，装好是停用的，要另外启用
    const response = target.value
      ? await pluginsApi.upgrade({
          id: target.value.id,
          concurrencyStamp: target.value.concurrencyStamp,
          fileId: fileId.value,
          grants,
        })
      : await pluginsApi.install({
          fileId: fileId.value,
          grants,
          remark: remark.value.trim() || null,
        })
    installed.value = response.plugin
    phase.value = 'done'
    emit('saved', response.plugin)
  }
  catch (error) {
    problem.value = messageOf(error)
  }
  finally {
    busy.value = false
  }
}
</script>

<template>
  <XhDialogRoot
    :open="show"
    :close-on-escape="!busy"
    :close-on-interact-outside="false"
    @update:open="(value: boolean) => (show = value)"
  >
    <XhDialogContent :style="dialogWidthStyle(760)">
      <XhDialogHeader>
        <XhDialogTitle>{{ title }}</XhDialogTitle>
      </XhDialogHeader>
      <XhDialogCloseTrigger v-if="!busy" />

      <XhDialogBody>
        <div class="plugin-wizard">
          <XhStepsRoot :count="steps.length" :value="stepIndex" size="sm" read-only :translations="{ list: title }">
            <XhStepsList>
              <XhStepsItem v-for="(step, index) in steps" :key="step" :value="index">
                <XhStepsTrigger>
                  <XhStepsIndicator>
                    {{ index + 1 }}
                  </XhStepsIndicator>
                  <XhStepsTitle>{{ step }}</XhStepsTitle>
                </XhStepsTrigger>
                <XhStepsSeparator />
              </XhStepsItem>
            </XhStepsList>
          </XhStepsRoot>

          <XhFileUploadRoot
            v-if="phase === 'upload'"
            accept=".xhplugin,.zip"
            :max-files="1"
            :files="NO_FILES"
            :disabled="busy"
            @file-accept="onFileAccept"
            @file-reject="onFileReject"
          >
            <XhFileUploadDropzone>
              <div class="plugin-wizard__dragger">
                <Icon icon="lucide:package-plus" class="plugin-wizard__dragger-icon" />
                <span>{{ busy ? t('plugins.installed.wizard.inspecting') : t('plugins.installed.wizard.dragger') }}</span>
                <span class="text-caption">{{ t('plugins.installed.wizard.dragger_hint') }}</span>
              </div>
            </XhFileUploadDropzone>
            <XhFileUploadHiddenInput />
          </XhFileUploadRoot>

          <template v-else-if="phase === 'review' && inspection">
            <XhDescriptionsRoot :columns="2" variant="outline" size="sm">
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('plugins.installed.fields.name') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>{{ inspection.name }}</XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('plugins.installed.fields.version') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>{{ inspection.version }}</XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('plugins.installed.fields.manifest_id') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>{{ inspection.manifestId }}</XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('plugins.installed.fields.publisher') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>{{ inspection.publisher || '-' }}</XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('plugins.installed.fields.isolation') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>{{ isolationLabel(t, inspection.isolation) }}</XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem>
                <XhDescriptionsLabel>{{ t('plugins.installed.fields.size') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>{{ formatFileSize(inspection.size) }}</XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem style="grid-column: span 2">
                <XhDescriptionsLabel>{{ t('plugins.installed.fields.sha256') }}</XhDescriptionsLabel>
                <XhDescriptionsValue><code class="plugin-wizard__mono">{{ inspection.sha256 }}</code></XhDescriptionsValue>
              </XhDescriptionsItem>
              <XhDescriptionsItem style="grid-column: span 2">
                <XhDescriptionsLabel>{{ t('plugins.installed.fields.signature') }}</XhDescriptionsLabel>
                <XhDescriptionsValue>
                  <span class="plugin-wizard__signature">
                    <XhTagRoot variant="subtle" size="sm" :tone="signatureTone(inspection.signature.status)">
                      <XhTagLabel>{{ signatureLabel(t, inspection.signature.status) }}</XhTagLabel>
                    </XhTagRoot>
                    <code v-if="inspection.signature.keyId" class="plugin-wizard__mono">{{ inspection.signature.keyId }}</code>
                  </span>
                </XhDescriptionsValue>
              </XhDescriptionsItem>
            </XhDescriptionsRoot>
            <XhAlertRoot v-if="inspection.signature.status !== 'Trusted'" tone="warning">
              <XhAlertIndicator>
                <Icon icon="lucide:shield-question" width="16" height="16" />
              </XhAlertIndicator>
              <XhAlertContent>
                <XhAlertDescription>{{ t('plugins.installed.wizard.untrusted_risk') }}</XhAlertDescription>
              </XhAlertContent>
            </XhAlertRoot>

            <template v-if="inspection.upgrade">
              <XhSeparator>{{ t('plugins.installed.sections.changes', { version: inspection.upgrade.fromVersion }) }}</XhSeparator>
              <PluginUpgradeChanges :upgrade="inspection.upgrade" />
            </template>

            <XhSeparator>{{ t('plugins.installed.sections.contributions') }}</XhSeparator>
            <PluginContributionsView :contributions="inspection.contributions" />

            <XhSeparator>{{ t('plugins.installed.sections.grants') }}</XhSeparator>
            <XhAlertRoot v-if="inspection.contributions.callbacks.length > 0" tone="warning">
              <XhAlertIndicator>
                <Icon icon="lucide:shield-alert" width="16" height="16" />
              </XhAlertIndicator>
              <XhAlertContent>
                <XhAlertDescription>{{ t('plugins.installed.wizard.callbacks_risk', { count: inspection.contributions.callbacks.length }) }}</XhAlertDescription>
              </XhAlertContent>
            </XhAlertRoot>
            <XhAlertRoot v-if="inspection.requiredGrants.includes(SCRIPT_GRANT)" tone="warning">
              <XhAlertIndicator>
                <Icon icon="lucide:file-code" width="16" height="16" />
              </XhAlertIndicator>
              <XhAlertContent>
                <XhAlertDescription>{{ t('plugins.installed.wizard.script_risk') }}</XhAlertDescription>
              </XhAlertContent>
            </XhAlertRoot>
            <div class="plugin-wizard__grants">
              <p class="m-0 text-caption text-fg-muted">
                {{ inspection.requiredGrants.length > 0 ? t('plugins.installed.wizard.required_grants') : t('plugins.installed.wizard.no_required_grants') }}
              </p>
              <ul v-if="inspection.requiredGrants.length > 0" class="plugin-wizard__grant-list">
                <li v-for="grant in inspection.requiredGrants" :key="grant">
                  <code class="plugin-wizard__mono">{{ grant }}</code>
                  <span class="text-caption text-fg-muted">{{ grantLabel(t, grant) }}</span>
                </li>
              </ul>
              <XhFieldRoot v-if="inspection.optionalGrants.length > 0">
                <XhFieldLabel>{{ t('plugins.installed.wizard.optional_grants') }}</XhFieldLabel>
                <XhFieldControl>
                  <XhCheckboxGroupRoot name="optionalGrants" :value="chosenOptional" @update:value="(value: string[]) => (chosenOptional = value)">
                    <XhCheckboxGroupItem v-for="grant in inspection.optionalGrants" :key="grant" :value="grant">
                      <XhCheckboxGroupIndicator />
                      <XhCheckboxGroupItemText>{{ grant }}（{{ grantLabel(t, grant) }}）</XhCheckboxGroupItemText>
                    </XhCheckboxGroupItem>
                  </XhCheckboxGroupRoot>
                </XhFieldControl>
              </XhFieldRoot>
              <XhFieldRoot v-if="!target">
                <XhFieldLabel>{{ t('plugins.installed.fields.remark') }}</XhFieldLabel>
                <XhFieldControl>
                  <XInput v-model:value="remark" name="remark" type="textarea" :rows="2" clearable />
                </XhFieldControl>
              </XhFieldRoot>
            </div>
          </template>

          <XhAlertRoot v-else-if="phase === 'done' && installed" tone="success">
            <XhAlertIndicator>
              <Icon icon="lucide:circle-check" width="16" height="16" />
            </XhAlertIndicator>
            <XhAlertContent>
              <XhAlertDescription>
                {{ target
                  ? t('plugins.installed.wizard.upgraded', { name: installed.name, version: installed.version })
                  : t('plugins.installed.wizard.installed', { name: installed.name, version: installed.version }) }}
              </XhAlertDescription>
            </XhAlertContent>
          </XhAlertRoot>

          <XhAlertRoot v-if="problem" tone="danger">
            <XhAlertIndicator>
              <Icon icon="lucide:circle-alert" width="16" height="16" />
            </XhAlertIndicator>
            <XhAlertContent>
              <XhAlertDescription>{{ problem }}</XhAlertDescription>
            </XhAlertContent>
          </XhAlertRoot>
        </div>
      </XhDialogBody>

      <XhDialogFooter>
        <template v-if="phase === 'review'">
          <XhButton variant="subtle" size="sm" :disabled="busy" @click="phase = 'upload'">
            {{ t('plugins.installed.wizard.reupload') }}
          </XhButton>
          <XhButton tone="brand" size="sm" :loading="busy" @click="install">
            {{ target ? t('plugins.installed.wizard.upgrade') : t('plugins.installed.wizard.install') }}
          </XhButton>
        </template>
        <XhButton v-else variant="subtle" size="sm" :disabled="busy" @click="show = false">
          {{ t('common.actions.close') }}
        </XhButton>
      </XhDialogFooter>
    </XhDialogContent>
  </XhDialogRoot>
</template>

<style scoped>
.plugin-wizard {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-3);
}

.plugin-wizard__dragger {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2);
  align-items: center;
  padding: var(--xh-space-3) 0;
  font-size: var(--xh-font-size-sm);
  color: var(--xh-fg-muted);
}

.plugin-wizard__dragger-icon {
  font-size: var(--xh-font-size-4xl);
}

.plugin-wizard__grants {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-2);
}

.plugin-wizard__grant-list {
  display: flex;
  flex-direction: column;
  gap: var(--xh-space-1);
  margin: 0;
  padding: 0;
  list-style: none;
}

.plugin-wizard__grant-list li {
  display: flex;
  flex-wrap: wrap;
  gap: var(--xh-space-2);
  align-items: baseline;
}

.plugin-wizard__signature {
  display: inline-flex;
  flex-wrap: wrap;
  gap: var(--xh-space-2);
  align-items: center;
  min-inline-size: 0;
}

.plugin-wizard__mono {
  font-family: var(--xh-font-family-mono);
  font-size: var(--xh-text-caption-size);
  word-break: break-all;
}
</style>
