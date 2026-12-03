<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="一个典型的中后台列表页：界面由壳层与列表页引擎拼出，菜单、按钮、行与列各由后端的页面登记、权限码、数据范围与字段安全决定" :min-width="610">
    <svg viewBox="0 0 760 400" role="img" aria-label="中后台列表页的构成与来源">
      <!-- 线框：外壳 -->
      <rect class="n-soft" x="10" y="10" width="460" height="380" rx="8" />

      <!-- 侧边菜单 -->
      <rect class="n" x="10" y="10" width="110" height="380" rx="8" />
      <text class="t bold c" x="58" y="36">侧边菜单</text>
      <rect class="n-gray" x="20" y="52" width="90" height="22" rx="4" />
      <text class="t3" x="28" y="67">工作台</text>
      <rect class="n-gray" x="20" y="80" width="90" height="22" rx="4" />
      <text class="t3" x="28" y="95">租户管理</text>
      <rect class="n-gray" x="20" y="108" width="90" height="22" rx="4" />
      <text class="t3" x="28" y="123">平台管理</text>
      <rect class="n-brand" x="30" y="136" width="80" height="22" rx="4" />
      <text class="t3" x="38" y="151">用户</text>
      <rect class="n-gray" x="30" y="164" width="80" height="22" rx="4" />
      <text class="t3" x="38" y="179">角色</text>
      <rect class="n-gray" x="30" y="192" width="80" height="22" rx="4" />
      <text class="t3" x="38" y="207">部门</text>
      <circle class="n-brand" cx="104" cy="31" r="9" />
      <text class="t3 c m bold" x="104" y="31">1</text>

      <!-- 顶栏与标签栏 -->
      <rect class="n" x="120" y="10" width="350" height="40" rx="0" />
      <text class="t2" x="132" y="35">顶栏：租户切换 · 消息 · 语言 · 偏好</text>
      <circle class="n-brand" cx="452" cy="30" r="9" />
      <text class="t3 c m bold" x="452" y="30">2</text>
      <rect class="n-gray" x="120" y="50" width="350" height="28" rx="0" />
      <text class="t3" x="132" y="68">标签栏：工作台 | 用户 | 角色</text>

      <!-- 查询区 -->
      <rect class="n" x="132" y="90" width="326" height="36" rx="6" />
      <text class="t2" x="144" y="113">查询区：关键字、状态、时间区间</text>
      <circle class="n-brand" cx="440" cy="108" r="9" />
      <text class="t3 c m bold" x="440" y="108">6</text>

      <!-- 工具栏 -->
      <rect class="n" x="132" y="134" width="326" height="32" rx="6" />
      <rect class="n-brand" x="142" y="140" width="48" height="20" rx="4" />
      <text class="t3 c" x="166" y="154">新增</text>
      <rect class="n" x="196" y="140" width="48" height="20" rx="4" />
      <text class="t3 c" x="220" y="154">导出</text>
      <rect class="n-danger" x="250" y="140" width="64" height="20" rx="4" />
      <text class="t3 c" x="282" y="154">批量删除</text>
      <circle class="n-brand" cx="440" cy="150" r="9" />
      <text class="t3 c m bold" x="440" y="150">3</text>

      <!-- 表格 -->
      <rect class="n" x="132" y="174" width="326" height="150" rx="6" />
      <rect class="n-gray" x="132" y="174" width="326" height="24" rx="6" />
      <text class="t3 bold" x="142" y="190">用户名</text>
      <text class="t3 bold" x="206" y="190">手机号</text>
      <text class="t3 bold" x="296" y="190">部门</text>
      <text class="t3 bold" x="348" y="190">状态</text>
      <text class="t3 bold" x="394" y="190">操作</text>
      <circle class="n-brand" cx="440" cy="186" r="9" />
      <text class="t3 c m bold" x="440" y="186">5</text>

      <text class="t3" x="142" y="218">alice</text>
      <text class="t3" x="206" y="218">138****1024</text>
      <text class="t3" x="296" y="218">研发部</text>
      <text class="t3 tg" x="348" y="218">启用</text>
      <text class="t3 tb" x="394" y="218">编辑</text>
      <text class="t3" x="142" y="244">bob</text>
      <text class="t3" x="206" y="244">139****2048</text>
      <text class="t3" x="296" y="244">研发部</text>
      <text class="t3 tg" x="348" y="244">启用</text>
      <text class="t3 tb" x="394" y="244">编辑</text>
      <text class="t3" x="142" y="270">carol</text>
      <text class="t3" x="206" y="270">137****4096</text>
      <text class="t3" x="296" y="270">市场部</text>
      <text class="t3 tw" x="348" y="270">停用</text>
      <text class="t3 tb" x="394" y="270">编辑</text>
      <circle class="n-brand" cx="440" cy="256" r="9" />
      <text class="t3 c m bold" x="440" y="256">4</text>

      <!-- 分页 -->
      <rect class="n" x="132" y="332" width="326" height="28" rx="6" />
      <text class="t3" x="144" y="350">共 128 条 · 每页 20 条 · 1 2 3 … 7</text>

      <!-- 来源说明 -->
      <rect class="n" x="490" y="12" width="260" height="56" rx="8" />
      <text class="t bold" x="504" y="34">1 侧边菜单</text>
      <text class="t2" x="504" y="56">页面登记汇总、按权限裁剪后下发</text>

      <rect class="n" x="490" y="76" width="260" height="56" rx="8" />
      <text class="t bold" x="504" y="98">2 顶栏</text>
      <text class="t2" x="504" y="120">切换租户即重签令牌、整页重建</text>

      <rect class="n" x="490" y="140" width="260" height="56" rx="8" />
      <text class="t bold" x="504" y="162">3 工具栏按钮</text>
      <text class="t2" x="504" y="184">按权限码显隐，后端每次调用再判定</text>

      <rect class="n" x="490" y="204" width="260" height="56" rx="8" />
      <text class="t bold" x="504" y="226">4 表格的行</text>
      <text class="t2" x="504" y="248">数据范围在后端查询时过滤</text>

      <rect class="n" x="490" y="268" width="260" height="56" rx="8" />
      <text class="t bold" x="504" y="290">5 表格的列</text>
      <text class="t2" x="504" y="312">字段安全在响应里脱敏或隐藏</text>

      <rect class="n" x="490" y="332" width="260" height="56" rx="8" />
      <text class="t bold" x="504" y="354">6 查询区、表格与分页</text>
      <text class="t2" x="504" y="376">列表页引擎 SchemaPage 按配置生成</text>
    </svg>
  </DiagramFrame>
</template>
