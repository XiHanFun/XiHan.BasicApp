import type { Component } from "vue";
import { defineXiHanTheme } from "@xihanfun/vitepress-theme";
import { defineAsyncComponent, h } from "vue";
import DocMap from "./components/DocMap.vue";
import SidebarFollow from "./components/SidebarFollow";
import "./diagram-kit/diagram.css";
import "./site.css";

// 配图：diagrams/ 下每个 XxxDiagram.vue 按文件名全局注册，正文直接写 <XxxDiagram />；按需加载，不进首屏包
const diagrams = import.meta.glob<{ default: Component }>("./diagrams/*Diagram.vue");

export default defineXiHanTheme({
  pageMarkdown: true,
  slots: {
    "sidebar-nav-after": () => h(SidebarFollow),
  },
  enhanceApp({ app }) {
    app.component("DocMap", DocMap);
    for (const [path, load] of Object.entries(diagrams)) {
      const name = path.slice(path.lastIndexOf("/") + 1, -".vue".length);
      app.component(name, defineAsyncComponent(load));
    }
  },
});
