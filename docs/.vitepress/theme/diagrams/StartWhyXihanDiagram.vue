<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";

const groups = [
  {
    title: "高颜值界面",
    tone: "is-brand",
    items: [
      { name: "XiHan.UI 设计系统", note: "样式只读语义令牌，换主色、切暗色、调密度整站一起变" },
      { name: "七种布局", note: "从左侧栏、顶部导航到内容全屏" },
      { name: "色弱、灰度与高对比度", note: "高对比度下描边换实色，半透明面板退回实底" },
    ],
  },
  {
    title: "顺手的交互",
    tone: "is-green",
    items: [
      { name: "灵动岛", note: "进度、已用时与结果在顶部胶囊里就地呈现" },
      { name: "应用内分屏", note: "两个页面左右并排，对照着看、边查边填" },
      { name: "配置跨设备同步", note: "偏好、收藏与页面设置在各设备间实时同步" },
      { name: "命令面板", note: "Ctrl / ⌘ + K 搜菜单，支持拼音首字母" },
    ],
  },
  {
    title: "前沿设计",
    tone: "is-purple",
    items: [
      { name: "一份契约，多种协议", note: "同一个操作发布为 HTTP、gRPC 与 MCP" },
      { name: "AI 助手", note: "按知识库回答，以调用方身份调用操作" },
      { name: "通行密钥与双因素", note: "私钥不离开设备，不怕钓鱼" },
      { name: "音视频通话", note: "浏览器之间直连，可共享屏幕" },
    ],
  },
  {
    title: "科学架构",
    tone: "",
    items: [
      { name: "能力包分层", note: "只能向下依赖，架构测试守护" },
      { name: "平台库与租户库分开", note: "租户只从令牌来，可选共库或独立库" },
      { name: "多层授权", note: "Deny、继承、委托、ABAC、数据范围、字段安全" },
      { name: "契约生成前端接口层", note: "前后端对不上，CI 直接失败" },
    ],
  },
];
</script>

<template>
  <DiagramFrame caption="四组特点：界面与交互是用户每天看得见的部分，前沿设计与科学架构是开发与运维每天用得上的部分" :min-width="520">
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
