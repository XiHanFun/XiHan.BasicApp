/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { InlineConfig, Plugin } from 'vite'
import fs from 'node:fs'
import path from 'node:path'
import vue from '@vitejs/plugin-vue'
import { XiHanUIResolver } from '@xihan-ui/vue/resolver'
import Components from 'unplugin-vue-components/vite'
import { build } from 'vite'
import { SHARED_MODULES } from './shared.ts'

export { pluginRuntimeHost } from './host.ts'
export { SHARED_MODULES } from './shared.ts'

/** 插件前端的构建选项 */
export interface PluginWebOptions {
  /** 插件短名：注入的样式按它去重 */
  name: string
  /** 前端源码目录：`pages/<页>.vue` 各出一个脚本页面 */
  root: string
  /** 产物目录：插件包里的 `web/`，`pages/<页>.vue` 构建成 `<页>.js` */
  outDir: string
}

/** 源码目录里的页面：`pages/<页>.vue` → 页名 → 完整路径 */
export function pageEntries(root: string): Record<string, string> {
  const dir = path.join(root, 'pages')
  const pages = fs.existsSync(dir)
    ? fs.readdirSync(dir).filter(file => file.endsWith('.vue'))
    : []
  // 一页都没有就中断构建，不打出空的插件
  if (pages.length === 0)
    throw new Error(`No script pages under ${dir}: every pages/<page>.vue becomes web/<page>.js`)
  return Object.fromEntries(pages.map(file => [
    file.slice(0, -'.vue'.length),
    path.join(dir, file),
  ]))
}

/** 是否宿主共用的模块（含子路径）：不打进插件，运行时由宿主的 import map 给出 */
export function isShared(id: string): boolean {
  return Object.keys(SHARED_MODULES).some(specifier => id === specifier || id.startsWith(`${specifier}/`))
}

/**
 * 样式并进脚本：脚本页面只是一个 ES 模块，宿主不会替它加 `<link>`
 * 页面第一次加载时把插件的样式写进一个 `<style data-xihan-plugin="<短名>">`，同一插件的其他页面不再重复写
 */
function injectStyles(name: string): Plugin {
  return {
    name: 'xihan:plugin-inject-styles',
    apply: 'build',
    enforce: 'post',
    /** 把打出来的样式并进各页面的入口脚本，样式文件从产物里删掉 */
    generateBundle(_, bundle) {
      const styles = Object.values(bundle).filter(output => output.type === 'asset' && output.fileName.endsWith('.css'))
      const css = styles.map(asset => asset.type === 'asset'
        ? String(asset.source)
        : '').join('\n')
      for (const asset of styles)
        delete bundle[asset.fileName]
      if (!css)
        return
      // 注入脚本先看同一插件的样式写过没有，写过就跳过；没有 document 的环境不执行
      const inject = `(()=>{if(typeof document==='undefined'||document.querySelector(${JSON.stringify(`style[data-xihan-plugin="${name}"]`)}))return;const s=document.createElement('style');s.dataset.xihanPlugin=${JSON.stringify(name)};s.textContent=${JSON.stringify(css)};document.head.append(s)})();\n`
      // 只加在入口块上，每个页面一个入口
      for (const output of Object.values(bundle)) {
        if (output.type === 'chunk' && output.isEntry)
          output.code = inject + output.code
      }
    },
  }
}

/**
 * 插件前端的 Vite 配置
 * 每个 `pages/<页>.vue` 构建成一个 ES 模块 `<页>.js`，缺省导出就是页面组件；宿主共用的模块设为外部依赖，
 * 模板里的 `Xh*` 由组件库的解析器按需从 `@xihan-ui/vue` 引入，样式并进脚本
 */
export function pluginWebConfig(options: PluginWebOptions): InlineConfig {
  return {
    configFile: false,
    root: options.root,
    logLevel: 'warn',
    define: {
      'process.env.NODE_ENV': JSON.stringify('production'),
    },
    plugins: [
      vue(),
      Components({
        resolvers: [
          XiHanUIResolver(),
        ],
        dirs: [],
        dts: false,
      }),
      injectStyles(options.name),
    ],
    build: {
      outDir: options.outDir,
      emptyOutDir: true,
      target: 'es2022',
      sourcemap: false,
      cssCodeSplit: false,
      lib: {
        entry: pageEntries(options.root),
        formats: ['es'],
        fileName: (_, entry) => `${entry}.js`,
        // 样式随后并进脚本（injectStyles），这个文件名不会出现在产物里
        cssFileName: options.name,
      },
      rolldownOptions: {
        external: isShared,
      },
    },
  }
}

/** 构建插件前端：产物写进 `outDir` */
export async function buildPluginWeb(options: PluginWebOptions): Promise<void> {
  await build(pluginWebConfig(options))
}
