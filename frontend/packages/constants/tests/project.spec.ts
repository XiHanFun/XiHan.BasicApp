/**
 * 产品与底座的链接：页脚列哪几个底座项目，地址都走 https
 */
import { describe, expect, it } from 'vitest'
import { FOUNDATION_PROJECTS } from '~/constants/project'

describe('页脚底座项目', () => {
  it('列出后端框架与前端组件库两项', () => {
    expect(FOUNDATION_PROJECTS.map(project => project.name)).toEqual([
      'XiHan.Framework',
      'XiHan.UI',
    ])
  })

  it('全部链接为 https 的 GitHub 地址，避免页脚出现明文 http 外链', () => {
    const invalid = FOUNDATION_PROJECTS.filter(
      project => !project.url.startsWith('https://github.com/'),
    )
    expect(invalid).toEqual([])
  })

  it('项目名与链接均不重复', () => {
    expect(new Set(FOUNDATION_PROJECTS.map(p => p.name)).size).toBe(FOUNDATION_PROJECTS.length)
    expect(new Set(FOUNDATION_PROJECTS.map(p => p.url)).size).toBe(FOUNDATION_PROJECTS.length)
  })
})
