/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 宿主与插件共用的模块：裸模块名 → plugin-runtime 里的入口文件名
 * 插件构建时把它们设为外部依赖，宿主的 import map 把它们指到应用自己的那一份
 */
export const SHARED_MODULES: Readonly<Record<string, string>> = {
  'vue': 'vue',
  'vue-router': 'vue-router',
  'pinia': 'pinia',
  'vue-i18n': 'vue-i18n',
  '@xihan-ui/vue': 'xihan-ui-vue',
  '@xihan-basicapp/plugin-runtime': 'index',
}
