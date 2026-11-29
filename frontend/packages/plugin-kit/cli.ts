/*
 * Copyright (c) 2021-Present XiHanFun and contributors.
 * Licensed under the MIT License. See LICENSE in the project root for license information.
 */

/**
 * 构建插件的前端：`pnpm plugin:build --name <短名> --root <源码目录> --out <产物目录>`
 * 源码目录里每个 `pages/<页>.vue` 构建成产物目录里的 `<页>.js`；产物目录就是插件包里的 `web/`
 */

import path from 'node:path'
import process from 'node:process'
import { parseArgs } from 'node:util'
import { buildPluginWeb } from './index.ts'

const { values } = parseArgs({
  options: {
    name: { type: 'string' },
    root: { type: 'string' },
    out: { type: 'string' },
  },
})

if (!values.name || !values.root || !values.out) {
  console.error('usage: pnpm plugin:build --name <short name> --root <source dir> --out <package web dir>')
  process.exit(2)
}

await buildPluginWeb({
  name: values.name,
  root: path.resolve(values.root),
  outDir: path.resolve(values.out),
})
process.stdout.write(`[plugin-kit] ${values.name}: ${path.resolve(values.out)}\n`)
