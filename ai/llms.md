来源：https://basicapp.docs.xihanfun.com/ai/llms

# LLMs.txt

本页说明文档站在构建时产出的机读资产及其用法，适用于为 AI 工具提供项目文档的开发者，以及维护本站文档的人。机读资产与站点正文出自同一批 Markdown 源文件，格式参照 [llms.txt 约定](https://llmstxt.org/)。

::: info 站点地址
本站部署在 `https://basicapp.docs.xihanfun.com`，机读资产里的绝对地址都写这个域名。没有部署的分支直接读仓库的 `docs/` 源文件。
:::

## 可用资源

<RefLlmsAssetsDiagram />

构建后在站点根目录下：

| 文件 | 说明 |
| --- | --- |
| `llms.txt` | 索引：站点标题与一句话简介、下列资产的入口与页数，再按栏目（开始、学习路线、概念、AI 辅助开发、后端手册、前端手册、部署）列出每页的标题、地址与一句话摘要 |
| `llms-full.txt` | 全站正文 |
| `llms-backend.txt` | 后端手册：能力包、操作契约、认证授权、多租户、数据与平台能力 |
| `llms-frontend.txt` | 前端手册：契约与请求、路由与菜单、权限、SchemaPage、主题、国际化与实时通信 |
| `llms-deployment.txt` | 部署：环境准备、Linux / Windows / Docker Compose、Nginx、多实例集群、配置中心、TURN、监控与日志、备份、升级与排障 |
| `<页面路径>.md` | 单页 Markdown，与页面同路径：`/api-guide.md`、`/backend/authentication.md`；目录首页是 `<目录>/index.md`，如 `/concepts/index.md` |

全站正文与分册由一页页拼成，页与页之间用 `---` 分隔，每页以 `来源：<页面地址>` 开头。正文是源文件去掉 frontmatter 后的 Markdown，只给 VitePress 看的写法会压平：`<code v-pre>` 改成行内代码，徽章改成行内代码，`[[toc]]` 去掉；围栏代码块原样保留。配图是站点组件，机读文本里只留下一行组件标签，配图要表达的内容都写在正文里。

每页正文上方的「取本页 Markdown」指向这一页的 `.md`。开发服务器（`pnpm dev`）上它指向 `/__markdown/<源文件路径>`，按需生成，内容与构建产物相同。

## 在 AI 工具中使用

能联网的工具直接给出索引地址，让它按需取页：

```text
阅读 https://basicapp.docs.xihanfun.com/llms.txt 了解 XiHan.BasicApp；按需读取其中列出的页面（地址后加 .md 取 Markdown）。
只看后端时读 llms-backend.txt，只看部署时读 llms-deployment.txt。
以文档、仓库根的 AGENTS.md 与 backend / frontend 的代码为准。
```

| 场景 | 做法 |
| --- | --- |
| 在仓库里开发 | 工具已经读到 `AGENTS.md` 与技能（见 [For Agents](./agents)）；要查概念与用法时让它读 `docs/` 下的源文件，或给出上面的地址 |
| 没有仓库的对话 | 把 `llms.txt` 的地址或某一册的内容交给它；一次对话只给用得上的分册，比全站正文省上下文 |
| 查框架或组件库 | 两边各有自己的机读文档，见框架文档的 [LLMs.txt](https://framework.docs.xihanfun.com/agents/llms) 与 XiHan.UI 的 [LLMs.txt](https://ui.docs.xihanfun.com/ai/llms) |

## 写文档时

机读资产由文档主题 `@xihanfun/vitepress-theme` 在构建结束时生成，本站只在 `docs/.vitepress/config.ts` 的 `llms` 里登记：

| 字段 | 作用 |
| --- | --- |
| `title` / `summary` | `llms.txt` 的标题与开头的简介 |
| `site` | 机读资产里绝对地址的前缀；不写时取 `docs/package.json` 的 `homepage`，两处都没有即构建失败 |
| `sections` | 栏目的顺序与名称，按源文件的顶层目录对应；没登记的目录排在最后、以目录名作栏目名 |
| `bundles` | 分册：名字、标题与收录的目录；某一册一页都没有时构建失败 |

`llms.txt` 里每页的一句话摘要取一级标题之后的第一段正文（跳过以 `<`、`:::`、`|` 等开头的段落），截到第一个句号。所以每页开头先写一句「本页说明……，适用于……」，配图与提示框放在这句之后。

## 相关

- [For Agents](./agents) · [MCP Server](./mcp)
