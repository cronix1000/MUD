<script setup lang="ts">
const props = withDefaults(defineProps<{
  variant?: 'primary' | 'ghost' | 'danger' | 'link'
  size?: 'sm' | 'md'
  loading?: boolean
  disabled?: boolean
  type?: 'button' | 'submit'
}>(), {
  variant: 'ghost',
  size: 'md',
  loading: false,
  disabled: false,
  type: 'button',
})

const variantClass = computed(() => ({
  primary: 'btn-primary',
  ghost: '',
  danger: 'btn-danger',
  link: 'btn-link',
}[props.variant]))

const sizeClass = computed(() => (props.size === 'sm' ? 'btn-compact' : ''))
</script>

<template>
  <button
    :type="type"
    :class="[variantClass, sizeClass]"
    :disabled="disabled || loading"
    :aria-busy="loading || undefined"
    @click="$emit('click', $event)"
  >
    <slot />
  </button>
</template>
