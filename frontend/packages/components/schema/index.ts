/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

export { actionConfirmText, deleteConfirmText, statusConfirmText } from './confirm-text'
export { schemaGuideChapter, schemaGuideTarget, schemaPageGuideChapter } from './guide'
export type { SchemaGuide } from './guide'
export { formatFieldText, renderFieldCell, yesNoText } from './renderer'
export { renderRowActionMenu } from './row-action-menu'
export type { RowMenuAction } from './row-action-menu'
export { default as SchemaActionPanel } from './SchemaActionPanel.vue'
export { default as SchemaImportDialog } from './SchemaImportDialog.vue'
export { default as SchemaPage } from './SchemaPage.vue'
export { default as SchemaPagination } from './SchemaPagination.vue'
export { default as SchemaSearchPanel } from './SchemaSearchPanel.vue'
export { default as SchemaSearchSettings } from './SchemaSearchSettings.vue'
export { default as SchemaTablePanel } from './SchemaTablePanel.vue'
export { default as SchemaTableSettings } from './SchemaTableSettings.vue'
export { default as SchemaTotals } from './SchemaTotals.vue'

export {
  toAdvancedFields,
  toColumns,
  toExportFields,
  toImportFields,
  toSearchFields,
} from './selectors'
export type {
  ActionSchema,
  ListFieldSchema,
  PageSchema,
  SchemaActionPayload,
  SchemaActionScope,
  SchemaColumn,
  SchemaExportCenter,
  SchemaFieldDataType,
  SchemaImportCenter,
  SchemaPageInstance,
  SchemaPageResult,
  SchemaQueryParams,
  SchemaResource,
  SchemaSelectOption,
  SchemaSortRule,
} from './types'

export { IMPORT_POLL_INTERVAL_MS, toImportColumns, useImportCenter } from './useImportCenter'
export type { UseImportCenter, UseImportCenterOptions } from './useImportCenter'

export { usePresetManager } from './usePresetManager'
export type { ConditionPreset, PresetSnapshot } from './usePresetManager'

export { useSchemaDictionaries } from './useSchemaDictionaries'
export type { UseSchemaDictionaries } from './useSchemaDictionaries'

export { downloadText, toCsv, useSchemaExport } from './useSchemaExport'
export type { UseSchemaExportOptions } from './useSchemaExport'

export { buildImportTemplate, parseCsv, useSchemaImport } from './useSchemaImport'
export type { ImportParsedRow, ImportRowError, ImportSummary, UseSchemaImport, UseSchemaImportOptions } from './useSchemaImport'

export { useSchemaTable } from './useSchemaTable'
export type { UseSchemaTableOptions } from './useSchemaTable'

export { useSearchSettings } from './useSearchSettings'
export type { SearchFieldSetting } from './useSearchSettings'

export { useTableSettings } from './useTableSettings'
export type { ColumnSetting, TableDensity, TableStyle, TableTotalsPlacement } from './useTableSettings'

export { applyRemotePageSetting, subscribeRemotePageSetting, useUserSettingSync } from './useUserSettingSync'
export type { UserSettingSync } from './useUserSettingSync'
