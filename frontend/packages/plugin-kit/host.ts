/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

import type { Plugin, Rolldown } from 'vite'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { SHARED_MODULES } from './shared.ts'

const runtimeDir = fileURLToPath(new URL('../plugin-runtime/', import.meta.url))

function entryName(file: string): string {
  return `plugin-${file}`
}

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
    configResolved(config) {
      base = config.base
    },
    transformIndexHtml: {
      order: 'post',
      handler(_html, context) {
        const imports: Record<string, string> = {}
        for (const [specifier, file] of Object.entries(SHARED_MODULES)) {
          if (context.bundle) {
            const chunk = Object.values(context.bundle).find((output): output is Rolldown.OutputChunk => output.type === 'chunk' && output.isEntry && output.name === entryName(file))
            if (!chunk)
              throw new Error(`The plugin runtime entry '${entryName(file)}' is missing from the bundle`)
            imports[specifier] = base + chunk.fileName
          }
          else {
            imports[specifier] = base + path.relative(root, sourceOf(file)).split(path.sep).join('/')
          }
        }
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
