<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="壳层的区域划分（以垂直布局为例）与偏好设置抽屉的四个页签：区域里的蓝字是管它的那一组设置，外观一组作用于全部区域与浮层" :width="760" :min-width="620">
    <svg viewBox="0 0 760 420" role="img" aria-label="布局区域与偏好设置的作用位置">
      <!-- 视口 -->
      <rect class="zone" x="16" y="16" width="476" height="388" rx="10" />
      <text class="t2" x="28" y="36">浏览器视口（以垂直布局为例）</text>

      <!-- 灵动岛 -->
      <rect class="n-gray" x="232" y="22" width="116" height="20" rx="10" />
      <text class="t3 c m" x="290" y="32">灵动岛（顶部正中）</text>

      <!-- 侧栏 -->
      <rect class="n-soft" x="28" y="52" width="120" height="340" rx="8" />
      <text class="t bold c" x="88" y="80">侧栏</text>
      <text class="t2 c" x="88" y="102">品牌与菜单</text>
      <text class="t3 c" x="88" y="124">宽 180–320 px</text>
      <text class="t3 c" x="88" y="142">可收起、悬停展开</text>
      <text class="t3 tb c" x="88" y="374">布局 › 侧栏</text>

      <!-- 顶栏 -->
      <rect class="n" x="160" y="52" width="320" height="48" rx="8" />
      <text class="t bold" x="176" y="72">顶栏</text>
      <text class="t2" x="176" y="90">面包屑 · 工具按钮 · 通知 · 用户菜单</text>
      <text class="t3 tb e" x="470" y="72">布局 › 顶栏 / 面包屑</text>

      <!-- 标签栏 -->
      <rect class="n" x="160" y="108" width="320" height="32" rx="8" />
      <text class="t2 m" x="176" y="124">标签栏</text>
      <text class="t3 tb e m" x="470" y="124">布局 › 标签栏</text>

      <!-- 内容区 -->
      <rect class="n-brand" x="160" y="148" width="320" height="186" rx="8" />
      <text class="t bold c" x="290" y="222">内容区</text>
      <text class="t2 c" x="290" y="244">当前页面，可分屏两页并排</text>
      <text class="t3 c" x="290" y="264">内容宽度：流式或定宽</text>
      <text class="t3 tb c" x="290" y="284">布局 › 内容</text>

      <!-- 悬浮工具栏 -->
      <rect class="n-gray" x="396" y="292" width="76" height="34" rx="8" />
      <text class="t3 c m" x="434" y="309">悬浮工具栏</text>

      <!-- 页脚 -->
      <rect class="n" x="160" y="342" width="320" height="50" rx="8" />
      <text class="t bold" x="176" y="362">页脚</text>
      <text class="t2" x="176" y="380">版权与开发信息</text>
      <text class="t3 tb e m" x="470" y="367">布局 › 页脚</text>

      <!-- 偏好设置抽屉 -->
      <rect class="zone-fill" x="516" y="16" width="228" height="388" rx="10" />
      <text class="t bold" x="530" y="40">偏好设置抽屉</text>
      <text class="t3 e" x="734" y="40">打开即预览，保存才落地</text>

      <rect class="n" x="530" y="54" width="200" height="88" rx="8" />
      <text class="t bold" x="544" y="74">外观</text>
      <text class="t2" x="544" y="94">明暗 · 主题色 · 圆角 · 密度</text>
      <text class="t2" x="544" y="112">字号 · 图表配色 · 动画 · 水印</text>
      <text class="t3" x="544" y="130">色弱 · 灰度 · 高对比度</text>

      <rect class="n" x="530" y="152" width="200" height="88" rx="8" />
      <text class="t bold" x="544" y="172">布局</text>
      <text class="t2" x="544" y="192">布局模式 · 内容宽度 · 侧栏</text>
      <text class="t2" x="544" y="210">顶栏 · 导航 · 面包屑 · 标签栏</text>
      <text class="t3" x="544" y="228">工具按钮位置 · 页脚</text>

      <rect class="n" x="530" y="250" width="200" height="56" rx="8" />
      <text class="t bold" x="544" y="270">快捷键</text>
      <text class="t2" x="544" y="290">命令面板 · 标签总览 · 锁屏 · 退出</text>

      <rect class="n" x="530" y="316" width="200" height="72" rx="8" />
      <text class="t bold" x="544" y="336">通用</text>
      <text class="t2" x="544" y="356">区域 · 时区 · 动态标题</text>
      <text class="t2" x="544" y="374">同步开关 · 检查更新</text>
    </svg>
  </DiagramFrame>
</template>
