/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { defineAsyncComponent } from 'vue'

// 重型编辑器（monaco、md-editor-v3、Tiptap）与通知正文渲染异步懒加载，不进首屏依赖图
export const XCodeEditor = defineAsyncComponent(() => import('./CodeEditor.vue'))
export const XMdEditor = defineAsyncComponent(() => import('./MdEditor.vue'))
export const XRichTextEditor = defineAsyncComponent(() => import('./RichTextEditor.vue'))
export const NotificationContent = defineAsyncComponent(() => import('./NotificationContent.vue'))

export { default as XChartInView } from './ChartInView.vue'
export { default as XContentEditorField } from './ContentEditorField.vue'
export type { DialogWidth } from './dialog-width'
export { dialogWidthStyle } from './dialog-width'
export { indexDropdownOptions, toDropdownCollection } from './dropdown-collection'
export { default as XEditModal } from './EditModal.vue'
export { default as XFileRefUpload } from './FileRefUpload.vue'
export type { GrantTransferGroup, GrantTransferItem, GrantTransferSide } from './grant-transfer'
export { default as XGrantTransfer } from './GrantTransfer.vue'
export type { ImageCropExportOptions, ImageCropSource } from './image-crop'
export { exportCroppedImage, initialCropRect, loadImageCropSource, releaseImageCropSource } from './image-crop'
export { default as XJsonBlock } from './JsonBlock.vue'
export { default as XPageShell } from './PageShell.vue'
export type { PermissionGrantItem, PermissionGroup } from './permission-grant-panel'
export { groupPermissions } from './permission-grant-panel'
export { default as XPermissionTransfer } from './PermissionTransfer.vue'
export { htmlPlainText } from './rich-text'
export { renderTag } from './tag-cell'
export { default as XUserAvatar } from './UserAvatar.vue'
// 把 (row) => VNodeChild 这类渲染函数塞进模板的稳定壳子
export { VNodeRender } from './VNodeRender'
export { default as XArtboard } from './XArtboard.vue'
export { default as XCascader } from './XCascader.vue'
export { default as XColorPicker } from './XColorPicker.vue'
export { default as XCombobox } from './XCombobox.vue'
export type { XDataTableColumn, XDataTablePagination } from './XDataTable.vue'
export { default as XDataTable } from './XDataTable.vue'
export { default as XDatePicker } from './XDatePicker.vue'
export { default as XDateRangePicker } from './XDateRangePicker.vue'
export { default as XDropdown } from './XDropdown.vue'
export { default as XFieldLabel } from './XFieldLabel.vue'
export { default as XHelpTip } from './XHelpTip.vue'
export { default as XIconButton } from './XIconButton.vue'
export { default as XImageCropDialog } from './XImageCropDialog.vue'
export { default as XInput } from './XInput.vue'
export { default as XNumberInput } from './XNumberInput.vue'
export { default as XPopconfirm } from './XPopconfirm.vue'
export { default as XSegmented } from './XSegmented.vue'
export { default as XSelect } from './XSelect.vue'
export { default as XSlider } from './XSlider.vue'
export { default as XTagsInput } from './XTagsInput.vue'
export { default as XTooltip } from './XTooltip.vue'
export { default as XTree } from './XTree.vue'
export { default as XTreeSelect } from './XTreeSelect.vue'
