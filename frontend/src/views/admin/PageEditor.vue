<script setup lang="ts">
import { watch } from 'vue'
import { useRouter } from 'vue-router'
import { WebEditor, type PageKind } from '../../lib/web-editor'
import { useEditorStore } from '../../stores/editor'

defineProps<{ id: string }>()

const router = useRouter()
const store = useEditorStore()

const listOf = (kind: PageKind) => ({ name: kind === 'post' ? 'admin-posts' : 'admin-pages' })

// direct link to a page the lists leave out ("editable": false): back to the list
watch(
	() => store.pageEditable,
	(editable) => {
		if (editable) return
		const list = listOf(store.pageKind)
		store.closePage() // resets the flag, else the next page opens with it
		void router.replace(list)
	},
)
</script>

<template>
	<WebEditor
		:page-id="id"
		public-base=""
		:preview-path="`/admin/pages/${id}/preview`"
		@back="(kind) => router.push(listOf(kind))"
	/>
</template>
