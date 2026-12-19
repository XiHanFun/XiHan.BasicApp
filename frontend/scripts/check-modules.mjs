#!/usr/bin/env node
// 门禁：src/modules/<包> 是模块自己的声明（main.ts 按 setup.ts 装配，不另列清单）：每个模块有 setup.ts、locales/ 与 views/，目录名与视图路径是 kebab-case，视图键全局唯一，供后端菜单的 component 字段映射（方案 6.5）
// 模块与后端包的对应由后端 PageViewsTests 双向核对：登记的组件都有视图，视图都有登记；二开加模块不改这个文件
import { readdirSync, statSync } from 'node:fs'
import { dirname, join, relative, resolve } from 'node:path'
import process from 'node:process'
import { fileURLToPath } from 'node:url'

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const MODULES = join(ROOT, 'src', 'modules')

/** 视图目录下全部 index.vue 的相对路径（不带扩展名），逐层往下；拼上模块名就是菜单 component 字段的值 */
function views(dir, prefix = '', out = []) {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const path = join(dir, entry.name)
    if (entry.isDirectory())
      views(path, `${prefix}${entry.name}/`, out)
    else if (entry.name === 'index.vue')
      out.push(`${prefix}index`)
  }
  return out
}

let failures = 0
const keys = new Map()
for (const name of readdirSync(MODULES)) {
  const dir = join(MODULES, name)
  if (!statSync(dir).isDirectory())
    continue
  if (!/^[a-z0-9-]+$/.test(name)) {
    failures++
    console.error(`[modules:check] 模块目录名必须是 kebab-case：src/modules/${name}`)
  }
  for (const required of ['setup.ts', 'locales', 'views']) {
    try {
      statSync(join(dir, required))
    }
    catch {
      failures++
      console.error(`[modules:check] src/modules/${name} 缺少 ${required}`)
    }
  }
  try {
    for (const view of views(join(dir, 'views'))) {
      if (!/^[a-z0-9/-]+$/.test(view)) {
        failures++
        console.error(`[modules:check] 视图路径必须是 kebab-case：${name}/${view}`)
      }
      const key = `${name}/${view}`
      if (keys.has(key)) {
        failures++
        console.error(`[modules:check] 视图键重复：${key}`)
      }
      keys.set(key, relative(ROOT, join(dir, 'views', view)))
    }
  }
  catch {}
}

if (failures > 0)
  process.exit(1)
console.log(`[modules:check] 通过（${keys.size} 个视图）`)
