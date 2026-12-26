import antfu from '@antfu/eslint-config'

export default antfu(
  {
    vue: true,
    typescript: true,
    formatters: {
      css: true,
      html: true,
    },
    rules: {
      'no-console': 'warn',
      'vue/component-name-in-template-casing': ['error', 'PascalCase'],
      // 模板里用了没导入的组件时 Vue 只会渲染一个零尺寸的未知元素，不报错；Xh* 由 vite.config.ts 的解析器自动解析，Router* 由 vue-router 全局注册
      'vue/no-undef-components': [
        'error',
        {
          ignorePatterns: ['Xh.*', 'RouterView', 'RouterLink'],
        },
      ],
      'vue/multi-word-component-names': 'off',
      '@typescript-eslint/no-explicit-any': 'warn',
    },
    ignores: [
      'src/types/components.d.ts',
      'packages/contracts/types.ts',
      'packages/contracts/operations.ts',
      'packages/contracts/permissions.ts',
      'packages/contracts/enums.ts',
      'contracts/**',
      'dist/**',
      'node_modules/**',
    ],
  },
  {
    // 门禁与生成脚本是命令行工具，结果写到标准输出
    name: 'xihan/scripts-console',
    files: ['scripts/**/*.mjs'],
    rules: {
      'no-console': 'off',
    },
  },
  {
    // packages 是前端底层基建，禁止反向依赖 src（应用层）
    name: 'xihan/packages-no-reverse-dep',
    files: ['packages/**/*.?([cm])[jt]s?(x)', 'packages/**/*.vue'],
    rules: {
      'no-restricted-imports': [
        'error',
        {
          patterns: [
            {
              group: [
                '@/*',
                '@/**',
                '../../src/**',
                '../../../src/**',
              ],
              message: 'packages 为前端底层基建，不得反向依赖 src（应用层）。',
            },
          ],
        },
      ],
    },
  },
  {
    // 按钮的加载指示位只在加载中才显示，放进去的图标平时看不见：图标放 XhButtonPrefix / XhButtonSuffix，指示位留空由组件库画加载环
    name: 'xihan/button-indicator-empty',
    files: ['packages/**/*.vue', 'src/**/*.vue'],
    rules: {
      // 选项整组覆盖预设，前三项是预设原有的
      'vue/no-restricted-syntax': [
        'error',
        'DebuggerStatement',
        'LabeledStatement',
        'WithStatement',
        {
          selector: 'VElement[rawName=\'XhButtonIndicator\'] > VElement',
          message: 'XhButtonIndicator 只在加载中显示，静态图标放 XhButtonPrefix 或 XhButtonSuffix，指示位留空。',
        },
        {
          // 前后缀之外的图标在加载中不淡出，会和加载环叠在一起
          selector: ':matches(VElement[rawName=\'XhButtonIndicator\'] ~ VElement[rawName=\'Icon\'], VElement[rawName=\'XhButtonIndicator\'] ~ VElement[rawName=\'span\'] > VElement[rawName=\'Icon\'])',
          message: '有加载环的按钮，图标放 XhButtonPrefix 或 XhButtonSuffix，加载时才会随文字一起淡出。',
        },
        {
          // 组件库表单的 submit 交出表单的值，不是浏览器事件，修饰符会在它身上调 preventDefault 而报错，提交就此中断
          selector: 'VElement[rawName=\'XhFormRoot\'] > VStartTag > VAttribute[directive=true] > VDirectiveKey[name.name=\'on\'][argument.name=\'submit\'][modifiers.length>0]',
          message: 'XhFormRoot 的 @submit 不带修饰符：它交出表单的值，浏览器的默认提交组件库已经拦掉。',
        },
      ],
    },
  },
  {
    // 组件的文件名就是组件名（defineOptions 的 name），文件树、开发工具与报错栈里是同一个名字
    // 页面不在此列：index.vue 的路径由后端页面登记决定，_core 下小写开头的是路由视图
    name: 'xihan/components-file-name',
    files: ['packages/**/*.vue', 'src/**/*.vue'],
    ignores: ['**/index.vue', 'packages/views/_core/**/[a-z]*.vue'],
    rules: {
      'vue/match-component-file-name': [
        'error',
        {
          extensions: ['vue'],
          shouldMatchCase: true,
        },
      ],
    },
  },
)
