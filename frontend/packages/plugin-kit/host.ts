/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Plugin, Rolldown } from 'vite'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { SHARED_MODULES } from './shared.ts'

const runtimeDir = fileURLToPath(new URL('../plugin-runtime/', import.meta.url))

/** 共用模块的入口名，构建后按它找回对应的产物块 */
function entryName(file: string): string {
  return `plugin-${file}`
}

/** 共用模块的源码路径：`index` 是插件运行时本身，其余在 shared 目录 */
function sourceOf(file: string): string {
  return path.join(runtimeDir, file === 'index'
    ? 'index.ts'
    : `shared/${file}.ts`)
}

/**
 * 宿主一侧：把插件共用的模块各出一个入口，并在 index.html 写入 import map
 * 入口只是 `export *` 再导出，与应用同一张模块图：插件拿到的 Vue、路由、状态、文案与组件库就是应用正在用的那一份
 * 开发态指到源码，由开发服务器改写成与应用相同的预构建地址；生产构建指到带散列的入口块
 */
export function pluginRuntimeHost(root: string): Plugin {
  let base = '/'
  return {
    name: 'xihan:plugin-runtime-host',
    /** 生产构建给每个共用模块各加一个入口；开发态直接指源码，不用加 */
    config(_, env) {
      if (env.command !== 'build')
        return undefined
      return {
        build: {
          rolldownOptions: {
            input: {
              index: path.join(root, 'index.html'),
              ...Object.fromEntries(Object.values(SHARED_MODULES).map(file => [
                entryName(file),
                sourceOf(file),
              ])),
            },
            // 应用构建缺省不保留入口的导出（入口没人引用）；这几个入口的导出就是给插件用的
            preserveEntrySignatures: 'exports-only',
          },
        },
      }
    },
    /** 记下部署前缀，import map 里的地址都以它开头 */
    configResolved(config) {
      base = config.base
    },
    transformIndexHtml: {
      order: 'post',
      /** 把每个共用模块名对应到实际地址，写成 import map 放到页面最前 */
      handler(_html, context) {
        const imports: Record<string, string> = {}
        for (const [specifier, file] of Object.entries(SHARED_MODULES)) {
          // 有产物清单即生产构建：按入口名找到带散列的文件
          if (context.bundle) {
            const chunk = Object.values(context.bundle).find((output): output is Rolldown.OutputChunk => output.type === 'chunk' && output.isEntry && output.name === entryName(file))
            if (!chunk)
              throw new Error(`The plugin runtime entry '${entryName(file)}' is missing from the bundle`)
            imports[specifier] = base + chunk.fileName
          }
          else {
            // 开发态指到源码，由开发服务器转换
            imports[specifier] = base + path.relative(root, sourceOf(file)).split(path.sep).join('/')
          }
        }
        // import map 要先于所有模块脚本，所以插在 head 最前
        return [
          {
            tag: 'script',
            attrs: { type: 'importmap' },
            children: JSON.stringify({ imports }),
            injectTo: 'head-prepend',
          },
        ]
      },
    },
  }
}
