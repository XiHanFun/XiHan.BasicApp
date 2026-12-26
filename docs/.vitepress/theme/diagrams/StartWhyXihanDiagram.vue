<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";

const groups = [
  {
    title: "界面",
    tone: "is-brand",
    items: [
      { name: "一个主色配出整站", note: "深浅色阶、亮色与暗色都由它算出" },
      { name: "七种布局", note: "从左侧菜单、顶部导航到内容全屏" },
      { name: "设置跟着账号走", note: "偏好、收藏与列设置在各设备间实时同步" },
    ],
  },
  {
    title: "交互",
    tone: "is-green",
    items: [
      { name: "应用内分屏", note: "两个页面左右并排，边查边填" },
      { name: "灵动岛", note: "上传、导出的进度收在顶部，换页面也不丢" },
      { name: "命令面板", note: "Ctrl / ⌘ + K，输入拼音首字母直达页面" },
    ],
  },
  {
    title: "业务",
    tone: "is-purple",
    items: [
      { name: "四款设计器", note: "流程、表单、报表、打印，拖拽完成" },
      { name: "聊天与 AI 助手", note: "音视频通话；助手查知识库、调用系统接口" },
      { name: "插件", note: "在独立进程里运行，装卸不用重新发版" },
    ],
  },
  {
    title: "开发",
    tone: "",
    items: [
      { name: "一个类就是一个接口", note: "可同时发布成 HTTP、gRPC 与 MCP 工具" },
      { name: "前端不手写接口", note: "调用函数与类型由契约生成，对不上 CI 就失败" },
      { name: "权限管到行和列", note: "再按时间、地点等条件收窄" },
    ],
  },
];
</script>

<template>
  <DiagramFrame caption="和常见后台框架比，特别之处集中在这四块；每一项在下文都有说明" :min-width="520">
    <div class="xd-grid swx-grid">
      <div v-for="group in groups" :key="group.title" class="xd-group">
        <div class="xd-group-title">{{ group.title }}</div>
        <div class="xd-col swx-list">
          <div v-for="item in group.items" :key="item.name" class="xd-node" :class="group.tone">
            <strong>{{ item.name }}</strong><small>{{ item.note }}</small>
          </div>
        </div>
      </div>
    </div>
  </DiagramFrame>
</template>

<style scoped>
.swx-grid {
  grid-template-columns: 1fr 1fr;
  align-items: stretch;
}

.swx-list {
  gap: 6px;
}
</style>
