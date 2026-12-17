/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import { defineAsyncComponent } from 'vue'

/** 四件玻璃动图：用到才加载，素材按明暗与播放段落各自取 */
export const XLayersArt = defineAsyncComponent(() => import('./XLayersArt.vue'))
export const XPillarsArt = defineAsyncComponent(() => import('./XPillarsArt.vue'))
export const XPanelsArt = defineAsyncComponent(() => import('./XPanelsArt.vue'))
export const XCubeArt = defineAsyncComponent(() => import('./XCubeArt.vue'))
