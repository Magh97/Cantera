import { apiRequest } from './client'

export interface InAppNotice {
  id: string
  key: string
  label: string
  group: string
  link: string | null
  createdAt: string
  readAt: string | null
}

export interface InAppInbox {
  unread: number
  items: InAppNotice[]
}

export interface NotificationEvent {
  key: string
  label: string
  group: string
  inApp: boolean
  email: boolean
  active: boolean
}

export function inAppInbox(token: string, unreadOnly = false): Promise<InAppInbox> {
  const suffix = unreadOnly ? '?unreadOnly=true' : ''
  return apiRequest<InAppInbox>(`/in-app-notifications${suffix}`, { token })
}

export function unreadCount(token: string): Promise<{ count: number }> {
  return apiRequest<{ count: number }>('/in-app-notifications/unread-count', { token })
}

export function markRead(token: string, id: string): Promise<InAppNotice> {
  return apiRequest<InAppNotice>(`/in-app-notifications/${id}/read`, { method: 'POST', body: {}, token })
}

export function markAllRead(token: string): Promise<{ read: number }> {
  return apiRequest<{ read: number }>('/in-app-notifications/read-all', {
    method: 'POST',
    body: {},
    token,
  })
}

export function notificationEvents(token: string): Promise<NotificationEvent[]> {
  return apiRequest<NotificationEvent[]>('/notification-events', { token })
}

export function updateNotificationEvent(
  token: string,
  key: string,
  body: { inApp: boolean; email: boolean; active: boolean },
): Promise<NotificationEvent> {
  return apiRequest<NotificationEvent>(`/notification-events/${encodeURIComponent(key)}`, {
    method: 'PATCH',
    body,
    token,
  })
}
