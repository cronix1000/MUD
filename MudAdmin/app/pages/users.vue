<script setup lang="ts">
import type { ConfirmOptions } from '~/components/ui/UiConfirmDialog.vue'

definePageMeta({ layout: 'admin' })

interface UserAccount {
  id: number
  username: string
  email: string | null
  is_admin: boolean
  created_at: string | null
  last_login_at: string | null
}

const auth = useAuth()
const toast = useToast()
const confirmRef = ref<{ ask: (opts: ConfirmOptions) => Promise<boolean> } | null>(null)

const { data, refresh } = await useFetch<{ users: UserAccount[] }>('/api/auth/users')
const users = computed(() => data.value?.users ?? [])
useStatusText(() => (data.value ? `${users.value.length} user(s)` : 'Loading…'))

function message(e: unknown, fallback: string) {
  const err = e as { data?: { statusMessage?: string }; message?: string }
  return err?.data?.statusMessage ?? err?.message ?? fallback
}

function when(iso: string | null): string {
  return iso ? new Date(iso).toLocaleString() : 'never'
}

const showNew = ref(false)
const newForm = reactive({ username: '', password: '', confirm: '', email: '', isAdmin: false })
const creating = ref(false)

async function createUser() {
  if (creating.value) return
  if (newForm.password !== newForm.confirm) {
    toast.error('The two passwords do not match.')
    return
  }
  creating.value = true
  try {
    await $fetch('/api/auth/users', {
      method: 'POST',
      body: { username: newForm.username.trim(), password: newForm.password, email: newForm.email.trim(), isAdmin: newForm.isAdmin },
    })
    toast.success(`Created ${newForm.username.trim()}`)
    showNew.value = false
    Object.assign(newForm, { username: '', password: '', confirm: '', email: '', isAdmin: false })
    await refresh()
  } catch (e: unknown) {
    toast.error(message(e, 'The user could not be created'))
  } finally {
    creating.value = false
  }
}

const editing = ref<UserAccount | null>(null)
const editForm = reactive({ password: '', confirm: '', email: '' })
const saving = ref(false)

function openEdit(user: UserAccount) {
  editing.value = user
  Object.assign(editForm, { password: '', confirm: '', email: user.email ?? '' })
}

async function saveEdit() {
  const user = editing.value
  if (!user || saving.value) return
  if (editForm.password && editForm.password !== editForm.confirm) {
    toast.error('The two passwords do not match.')
    return
  }
  saving.value = true
  try {
    await $fetch(`/api/auth/users/${user.id}`, {
      method: 'PUT',
      body: {
        ...(editForm.password ? { password: editForm.password } : {}),
        email: editForm.email.trim() || null,
      },
    })
    toast.success(`Saved ${user.username}`)
    editing.value = null
    await refresh()
  } catch (e: unknown) {
    toast.error(message(e, 'The user could not be saved'))
  } finally {
    saving.value = false
  }
}

async function toggleAdmin(user: UserAccount) {
  if (user.is_admin) {
    const ok = await confirmRef.value?.ask({
      title: 'Remove administrator access',
      body: `Take the administrator flag away from ${user.username}?\n\nThey are signed out at once and can no longer open these tools.`,
      confirmLabel: 'Remove',
      danger: true,
    })
    if (!ok) return
  }
  try {
    await $fetch(`/api/auth/users/${user.id}`, { method: 'PUT', body: { isAdmin: !user.is_admin } })
    await refresh()
  } catch (e: unknown) {
    toast.error(message(e, 'The user could not be changed'))
  }
}

async function removeUser(user: UserAccount) {
  const ok = await confirmRef.value?.ask({
    title: 'Delete user',
    body: `Delete ${user.username}?\n\nThis cannot be undone.`,
    confirmLabel: 'Delete',
    danger: true,
  })
  if (!ok) return
  try {
    await $fetch(`/api/auth/users/${user.id}`, { method: 'DELETE' })
    toast.success(`Deleted ${user.username}`)
    await refresh()
  } catch (e: unknown) {
    toast.error(message(e, 'The user could not be deleted'))
  }
}
</script>

<template>
  <div class="space-y-2">
    <div class="toolbar">
      <span class="font-bold">Users</span>
      <span class="text-dim">{{ users.length }} user(s), {{ users.filter((u) => u.is_admin).length }} administrator(s)</span>
      <span class="flex-1"></span>
      <UiButton size="sm" variant="primary" @click="showNew = true">New user</UiButton>
    </div>

    <p class="text-dim">
      Anyone with the administrator flag can sign in to these tools. Other accounts exist for linking player characters to a person later.
    </p>

    <div class="listview-box">
      <table class="listview">
        <thead>
          <tr>
            <th>User name</th>
            <th>Email</th>
            <th>Administrator</th>
            <th>Created</th>
            <th>Last sign-in</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="user in users" :key="user.id" :class="auth.user.value?.id === user.id ? 'is-selected' : ''">
            <td>
              <span class="font-mono font-bold">{{ user.username }}</span>
              <span v-if="auth.user.value?.id === user.id" class="text-dim ml-1">(you)</span>
            </td>
            <td class="truncate max-w-64" :title="user.email ?? ''">{{ user.email || '—' }}</td>
            <td>
              <input
                type="checkbox"
                :checked="user.is_admin"
                :disabled="auth.user.value?.id === user.id"
                :title="auth.user.value?.id === user.id ? 'You cannot remove your own administrator flag' : ''"
                aria-label="Administrator"
                @change="toggleAdmin(user)"
              />
            </td>
            <td class="whitespace-nowrap">{{ when(user.created_at) }}</td>
            <td class="whitespace-nowrap">{{ when(user.last_login_at) }}</td>
            <td class="whitespace-nowrap text-right">
              <button type="button" class="btn-link" @click="openEdit(user)">Password / email</button>
              <button
                v-if="auth.user.value?.id !== user.id"
                type="button"
                class="btn-link btn-danger ml-3"
                @click="removeUser(user)"
              >Delete</button>
            </td>
          </tr>
          <tr v-if="!users.length">
            <td colspan="6" class="text-dim text-center py-3">No users yet.</td>
          </tr>
        </tbody>
      </table>
    </div>

    <UiDialog v-if="showNew" title="New user" icon="lock" width="480px" @close="showNew = false">
      <form class="dialog-body flex-col gap-2" @submit.prevent="createUser">
        <p class="text-dim">User names are 3 to 32 letters, digits, dots, dashes or underscores. Passwords need at least 8 characters.</p>
        <div class="grid grid-cols-[124px_1fr] gap-x-3 gap-y-2 items-center">
          <label for="new-username">User name</label>
          <input id="new-username" v-model="newForm.username" autocomplete="off" spellcheck="false" />
          <label for="new-password">Password</label>
          <input id="new-password" v-model="newForm.password" type="password" autocomplete="new-password" />
          <label for="new-confirm">Confirm password</label>
          <input id="new-confirm" v-model="newForm.confirm" type="password" autocomplete="new-password" />
          <label for="new-email">Email (optional)</label>
          <input id="new-email" v-model="newForm.email" type="email" autocomplete="off" spellcheck="false" />
        </div>
        <label class="flex items-center gap-2">
          <input v-model="newForm.isAdmin" type="checkbox" />
          Administrator — can sign in to these tools
        </label>
        <div class="dialog-actions">
          <UiButton size="sm" @click="showNew = false">Cancel</UiButton>
          <UiButton size="sm" variant="primary" type="submit" :loading="creating">Create</UiButton>
        </div>
      </form>
    </UiDialog>

    <UiDialog v-if="editing" :title="`Change ${editing.username}`" icon="lock" width="480px" @close="editing = null">
      <form class="dialog-body flex-col gap-2" @submit.prevent="saveEdit">
        <p class="text-dim">Leave the password empty to keep the current one. Changing it signs this user out everywhere else.</p>
        <div class="grid grid-cols-[124px_1fr] gap-x-3 gap-y-2 items-center">
          <label for="edit-password">New password</label>
          <input id="edit-password" v-model="editForm.password" type="password" autocomplete="new-password" />
          <label for="edit-confirm">Confirm password</label>
          <input id="edit-confirm" v-model="editForm.confirm" type="password" autocomplete="new-password" />
          <label for="edit-email">Email (optional)</label>
          <input id="edit-email" v-model="editForm.email" type="email" autocomplete="off" spellcheck="false" />
        </div>
        <div class="dialog-actions">
          <UiButton size="sm" @click="editing = null">Cancel</UiButton>
          <UiButton size="sm" variant="primary" type="submit" :loading="saving">Save</UiButton>
        </div>
      </form>
    </UiDialog>

    <UiConfirmDialog ref="confirmRef" />
  </div>
</template>
