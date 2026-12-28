<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import LeftSidebar from './LeftSidebar.vue'
import BlockSettingsPanel from './BlockSettingsPanel.vue'
import PageColumnProbe from './PageColumnProbe.vue'
import { useEditorStore } from '../../../stores/editor'
import { useInstanceStore } from '../../../stores/instance'
import { useSelection } from '../composables/useSelection'
import { useIsMobile } from '../composables/useIsMobile'

const store = useEditorStore()
const { clear } = useSelection()
const isMobile = useIsMobile()

/*
 * Canvas width. Default: the core page's reading column (max 768 like PageContent). With `editor.canvasWidth`
 * (full-width sites): all the space between the sidebars, laid out at least that wide and zoomed down to fit, so
 * container queries see the desktop width. Phones: no zoom (unusably small), the real width. The blocks get the column the
 * public page gives them there (PageColumnProbe): all of it on full-width pages, a post's text column in posts.
 */
const designWidth = computed(() => useInstanceStore().config.editorCanvasWidth ?? null)
const mainEl = ref<HTMLElement | null>(null)
const available = ref(0)
let observer: ResizeObserver | null = null
onMounted(() => {
	if (!mainEl.value) return
	observer = new ResizeObserver(() => (available.value = mainEl.value?.clientWidth ?? 0))
	observer.observe(mainEl.value)
})
onBeforeUnmount(() => observer?.disconnect())
/*
 * Mobile view (header toggle, desktop only): the column at a phone's width in a frame, unzoomed. The frame is the
 * `canvas` container then, so wide/full blocks don't overhang it (BlockWrapper).
 */
const MOBILE_VIEW_WIDTH = 390
const mobileView = computed(() => store.mobileView && !isMobile.value)

const zoomed = computed(() => {
	if (!designWidth.value || isMobile.value || mobileView.value || available.value === 0) return null
	const width = Math.max(available.value, designWidth.value)
	return { width, zoom: available.value / width }
})

const column = ref<{ left: number; width: number } | null>(null)
const columnStyle = computed(() =>
	designWidth.value && column.value
		? { marginLeft: `${column.value.left}%`, width: `${column.value.width}%` }
		: undefined,
)

function handleMainClick(e: MouseEvent) {
	// root BlockList fills the canvas, so empty space isn't `main` itself any more
	if (!(e.target as HTMLElement).closest('[data-block-id]')) clear()
}
</script>

<template>
	<!-- md+: flex row, canvas takes what the open sidebars leave but never < 320px; then the sidebar slots shrink and
		their panels (absolute) overlap the canvas. Widths: md both 240, lg left 240 / right 280, xl both 280.
		Below md the sidebars are full-screen modals. Open/close: slot width animates from 0 (md+), panel slides in from
		its edge; overflow-x-clip hides it while outside -->
	<div class="relative flex h-[calc(100vh-56px)] overflow-x-clip">
		<Transition
			enter-active-class="transition-[width] duration-200 ease-out *:transition-[translate] *:duration-200 *:ease-out motion-reduce:transition-none motion-reduce:*:transition-none"
			enter-from-class="md:w-0! *:-translate-x-full"
			leave-active-class="transition-[width] duration-150 ease-in *:transition-[translate] *:duration-150 *:ease-in motion-reduce:transition-none motion-reduce:*:transition-none"
			leave-to-class="md:w-0! *:-translate-x-full"
		>
			<aside
				v-if="store.showInserterSidebar"
				class="fixed inset-x-0 top-56 bottom-0 z-30 md:relative md:inset-auto md:w-240 md:min-w-0 xl:w-280"
			>
				<div
					class="h-full overflow-hidden bg-gray-50 md:absolute md:inset-y-0 md:left-0 md:w-240 md:border-r md:border-gray-200 xl:w-280"
				>
					<LeftSidebar />
				</div>
			</aside>
		</Transition>

		<!-- .site-theme: the instance's site theme applies to the canvas (WYSIWYG); chrome in it uses the cms-* tokens.
			font-sans again: the inherited font is the admin's, resolved outside .site-theme -->
		<main
			ref="mainEl"
			class="site-theme font-sans scrollbar-thin scrollbar-stable flex h-full min-w-320 flex-1 flex-col overflow-y-auto"
			:class="mobileView ? 'bg-gray-100 px-24 py-24' : '@container/canvas bg-white'"
			@click="handleMainClick"
		>
			<!-- mobile: selected block's toolbar is teleported here (BlockWrapper); always rendered so the target exists -->
			<div
				v-show="store.selectedBlockId"
				id="editor-mobile-toolbar"
				class="sticky top-0 z-20 md:hidden"
				data-testid="mobile-block-toolbar"
				@click.stop
			></div>
			<!-- grow + flex: root BlockList fills the canvas, so any drop below the last block appends.
				@container: blocks size by this column (same as the public <article>), not the window.
				isolate: blocks' negative-z backgrounds stay above the canvas's white -->
			<div
				class="relative isolate flex grow flex-col pt-48"
				:class="[
					mobileView
						? '@container/canvas mx-auto shrink-0 rounded-lg bg-white shadow-xs ring-1 ring-gray-200'
						: '@container',
					mobileView
						? !designWidth && 'px-24'
						: designWidth
							? zoomed
								? 'shrink-0'
								: 'w-full'
							: 'mx-auto w-full max-w-3xl px-24',
				]"
				:style="
					mobileView
						? { width: `${MOBILE_VIEW_WIDTH}px` }
						: zoomed
							? { width: `${zoomed.width}px`, zoom: zoomed.zoom, '--canvas-unzoom': 1 / zoomed.zoom }
							: undefined
				"
				:data-mobile-view="mobileView || undefined"
				data-testid="editor-canvas-column"
			>
				<PageColumnProbe
					v-if="designWidth"
					:key="`${store.pageKind}:${store.pageTemplate}`"
					:kind="store.pageKind"
					:template="store.pageTemplate"
					@measure="column = $event"
				/>
				<div
					class="flex grow flex-col"
					:style="columnStyle"
					:data-page-kind="store.pageKind"
					:data-page-template="store.pageTemplate ?? undefined"
					data-testid="editor-block-column"
				>
					<slot />
				</div>
			</div>
		</main>

		<Transition
			enter-active-class="transition-[width] duration-200 ease-out *:transition-[translate] *:duration-200 *:ease-out motion-reduce:transition-none motion-reduce:*:transition-none"
			enter-from-class="md:w-0! *:translate-x-full"
			leave-active-class="transition-[width] duration-150 ease-in *:transition-[translate] *:duration-150 *:ease-in motion-reduce:transition-none motion-reduce:*:transition-none"
			leave-to-class="md:w-0! *:translate-x-full"
		>
			<aside
				v-if="store.showSettingsPanel"
				class="fixed inset-x-0 top-56 bottom-0 z-30 md:relative md:inset-auto md:w-240 md:min-w-0 lg:w-280"
			>
				<div
					class="h-full overflow-hidden bg-gray-50 md:absolute md:inset-y-0 md:right-0 md:w-240 md:border-l md:border-gray-200 lg:w-280"
				>
					<BlockSettingsPanel />
				</div>
			</aside>
		</Transition>
	</div>
</template>
