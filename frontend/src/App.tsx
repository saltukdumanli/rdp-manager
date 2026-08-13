import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react'
import {
  App as AntApp,
  Alert,
  Button,
  Checkbox,
  Col,
  ConfigProvider,
  Divider,
  Drawer,
  Empty,
  Form,
  Input,
  InputNumber,
  Layout,
  Menu,
  Modal,
  Row,
  Select,
  Segmented,
  Space,
  Statistic,
  Switch,
  Table,
  Tabs,
  Tag,
  Tooltip,
  Typography,
  theme,
} from 'antd'
import type { MenuProps, TableProps, TabsProps } from 'antd'
import {
  AppstoreOutlined,
  CheckCircleOutlined,
  ClockCircleOutlined,
  CodeOutlined,
  CopyOutlined,
  DeleteOutlined,
  DesktopOutlined,
  EditOutlined,
  FolderOpenOutlined,
  GlobalOutlined,
  HistoryOutlined,
  PlayCircleOutlined,
  PlusOutlined,
  ReloadOutlined,
  SearchOutlined,
  SettingOutlined,
  StarFilled,
  StarOutlined,
  ThunderboltOutlined,
  WifiOutlined,
} from '@ant-design/icons'
import { api } from './api'
import type {
  AppSettings,
  Connection,
  ConnectionDisplaySettings,
  ConnectionType,
  DisplayMode,
  Group,
  HistoryItem,
  MonitorDetectionResult,
  MonitorInfo,
  ResolutionMode,
  SshAuthenticationType,
  UpsertConnectionRequest,
} from './types'
import {
  defaultLanguage,
  isAppLanguage,
  languageDirection,
  languageOptions,
  languageStorageKey,
  translate,
} from './i18n'
import type { AppLanguage, TranslationKey } from './i18n'
import './App.css'

type Screen = 'dashboard' | 'connections' | 'terminals' | 'groups' | 'settings' | 'history'

type TerminalLayoutMode = 'tabs' | 'columns' | 'rows' | 'grid'

interface SshTerminalTab {
  id: string
  connectionId: string
  title: string
  subtitle: string
}

interface SshTerminalWorkspace {
  id: string
  name: string
  tabs: SshTerminalTab[]
  activeTabId: string | null
  layoutMode: TerminalLayoutMode
}

interface TerminalWorkspaceState {
  workspaces: SshTerminalWorkspace[]
  activeWorkspaceId: string
}

type AppTranslator = (key: TranslationKey, params?: Record<string, string | number>) => string

interface I18nContextValue {
  language: AppLanguage
  setLanguage: (language: AppLanguage) => void
  direction: 'ltr' | 'rtl'
  t: AppTranslator
}

const I18nContext = createContext<I18nContextValue | null>(null)

const maxTerminalBufferLength = 120000
const terminalWorkspacesStorageKey = 'rdp-manager-terminal-workspaces-v1'

const defaultDisplaySettings: ConnectionDisplaySettings = {
  displayMode: 'Windowed',
  selectedMonitorIds: [],
  resolutionMode: 'Dynamic',
  width: 1920,
  height: 1080,
  enableClipboard: true,
  enableAudio: false,
  enableDriveRedirection: false,
  enableSmartSizing: false,
  enableFullscreenFloatbar: true,
  ignoreCertificateWarning: false,
  customArguments: '',
}

const defaultConnectionForm: UpsertConnectionRequest = {
  type: 'Rdp',
  name: '',
  host: '',
  port: 3389,
  domain: '',
  username: '',
  sshAuthenticationType: 'Password',
  sshPrivateKeyPath: '',
  sshCertificatePath: '',
  groupId: null,
  tags: [],
  notes: '',
  password: '',
  savePassword: false,
  isFavorite: false,
  displaySettings: defaultDisplaySettings,
}

const displayModeOptions: { value: DisplayMode; labelKey: TranslationKey }[] = [
  { value: 'Single', labelKey: 'display.single' },
  { value: 'Windowed', labelKey: 'display.windowed' },
  { value: 'Fullscreen', labelKey: 'display.fullscreen' },
  { value: 'AllMonitors', labelKey: 'display.allMonitors' },
  { value: 'SelectedMonitors', labelKey: 'display.selectedMonitors' },
  { value: 'Span', labelKey: 'display.span' },
]

const resolutionModeOptions: { value: ResolutionMode; labelKey: TranslationKey }[] = [
  { value: 'Dynamic', labelKey: 'display.dynamic' },
  { value: 'Fixed', labelKey: 'display.fixed' },
]

const connectionTypeOptions: { value: ConnectionType; label: string }[] = [
  { value: 'Rdp', label: 'RDP' },
  { value: 'Ssh', label: 'SSH' },
]

const sshAuthenticationOptions: { value: SshAuthenticationType; labelKey: TranslationKey }[] = [
  { value: 'Password', labelKey: 'auth.password' },
  { value: 'PrivateKey', labelKey: 'auth.privateKey' },
  { value: 'Certificate', labelKey: 'auth.certificate' },
  { value: 'Ppk', labelKey: 'auth.ppk' },
]

const terminalLayoutOptions: { value: TerminalLayoutMode; labelKey: TranslationKey }[] = [
  { value: 'tabs', labelKey: 'terminal.layoutTabs' },
  { value: 'columns', labelKey: 'terminal.layoutColumns' },
  { value: 'rows', labelKey: 'terminal.layoutRows' },
  { value: 'grid', labelKey: 'terminal.layoutGrid' },
]

function createClientId(prefix: string) {
  const random =
    typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
      ? crypto.randomUUID()
      : `${Date.now()}-${Math.random().toString(36).slice(2, 10)}`
  return `${prefix}-${random}`
}

function createTerminalWorkspace(name = 'Default'): SshTerminalWorkspace {
  return {
    id: createClientId('workspace'),
    name,
    tabs: [],
    activeTabId: null,
    layoutMode: 'tabs',
  }
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null
}

function isTerminalLayoutMode(value: unknown): value is TerminalLayoutMode {
  return value === 'tabs' || value === 'columns' || value === 'rows' || value === 'grid'
}

function normalizeStoredTerminalWorkspace(value: unknown, index: number): SshTerminalWorkspace | null {
  if (!isRecord(value)) {
    return null
  }

  const id = typeof value.id === 'string' && value.id.trim() ? value.id : createClientId('workspace')
  const name =
    typeof value.name === 'string' && value.name.trim() ? value.name.trim() : `Workspace ${index + 1}`
  const layoutMode = isTerminalLayoutMode(value.layoutMode) ? value.layoutMode : 'tabs'

  return {
    id,
    name,
    tabs: [],
    activeTabId: null,
    layoutMode,
  }
}

function normalizeTerminalWorkspaceState(state: TerminalWorkspaceState): TerminalWorkspaceState {
  if (state.workspaces.length > 0 && state.workspaces.some((workspace) => workspace.id === state.activeWorkspaceId)) {
    return state
  }

  const fallbackWorkspace = state.workspaces[0] ?? createTerminalWorkspace()
  return {
    workspaces: state.workspaces.length > 0 ? state.workspaces : [fallbackWorkspace],
    activeWorkspaceId: fallbackWorkspace.id,
  }
}

function loadTerminalWorkspaceState(): TerminalWorkspaceState {
  const fallbackWorkspace = createTerminalWorkspace()
  const fallbackState = { workspaces: [fallbackWorkspace], activeWorkspaceId: fallbackWorkspace.id }

  if (typeof window === 'undefined') {
    return fallbackState
  }

  try {
    const raw = window.localStorage.getItem(terminalWorkspacesStorageKey)
    if (!raw) {
      return fallbackState
    }

    const parsed: unknown = JSON.parse(raw)
    if (!isRecord(parsed) || !Array.isArray(parsed.workspaces)) {
      return fallbackState
    }

    const workspaces = parsed.workspaces
      .map((workspace, index) => normalizeStoredTerminalWorkspace(workspace, index))
      .filter((workspace): workspace is SshTerminalWorkspace => Boolean(workspace))

    if (workspaces.length === 0) {
      return fallbackState
    }

    const activeWorkspaceId =
      typeof parsed.activeWorkspaceId === 'string' &&
      workspaces.some((workspace) => workspace.id === parsed.activeWorkspaceId)
        ? parsed.activeWorkspaceId
        : workspaces[0].id

    return { workspaces, activeWorkspaceId }
  } catch {
    return fallbackState
  }
}

function reorderById<T extends { id: string }>(items: T[], sourceId: string, targetId: string) {
  if (sourceId === targetId) {
    return items
  }

  const sourceIndex = items.findIndex((item) => item.id === sourceId)
  const targetIndex = items.findIndex((item) => item.id === targetId)

  if (sourceIndex < 0 || targetIndex < 0) {
    return items
  }

  const next = [...items]
  const [moved] = next.splice(sourceIndex, 1)
  next.splice(targetIndex, 0, moved)
  return next
}

function useI18n() {
  const context = useContext(I18nContext)
  if (!context) {
    throw new Error('I18n context is not available')
  }
  return context
}

function loadLanguage(): AppLanguage {
  if (typeof window === 'undefined') {
    return defaultLanguage
  }

  const stored = window.localStorage.getItem(languageStorageKey)
  return isAppLanguage(stored) ? stored : defaultLanguage
}

function localizedKeyOptions<T extends string>(
  options: { value: T; labelKey: TranslationKey }[],
  t: AppTranslator,
) {
  return options.map((option) => ({ value: option.value, label: t(option.labelKey) }))
}

function localizedConnectionTypeOptions() {
  return connectionTypeOptions
}

function App() {
  const [language, setLanguage] = useState<AppLanguage>(loadLanguage)
  const direction = languageDirection(language)
  const t = useCallback<AppTranslator>(
    (key, params) => translate(language, key, params),
    [language],
  )
  const i18nContext = useMemo(
    () => ({ language, setLanguage, direction, t }),
    [direction, language, t],
  )

  useEffect(() => {
    window.localStorage.setItem(languageStorageKey, language)
    document.documentElement.lang = language === 'yp' ? 'ja' : language
    document.documentElement.dir = direction
  }, [direction, language])

  return (
    <I18nContext.Provider value={i18nContext}>
      <ConfigProvider
        direction={direction}
        theme={{
          algorithm: theme.defaultAlgorithm,
          token: {
            colorPrimary: '#176b5b',
            colorInfo: '#2563eb',
            colorSuccess: '#198754',
            colorWarning: '#b7791f',
            borderRadius: 6,
            fontFamily:
              "Inter, ui-sans-serif, system-ui, -apple-system, BlinkMacSystemFont, 'Segoe UI', sans-serif",
          },
        }}
      >
        <AntApp>
          <BackendHealthGate>
            <RdpManagerApp />
          </BackendHealthGate>
        </AntApp>
      </ConfigProvider>
    </I18nContext.Provider>
  )
}

function BackendHealthGate({ children }: { children: React.ReactNode }) {
  const { t } = useI18n()
  const [isReady, setIsReady] = useState(false)
  const [attempt, setAttempt] = useState(0)
  const [lastError, setLastError] = useState<string | null>(null)

  useEffect(() => {
    let disposed = false
    let retryHandle = 0

    const checkHealth = async () => {
      try {
        const health = await api.health()
        if (!disposed && health.status === 'ok') {
          setIsReady(true)
          setLastError(null)
        }
      } catch (error) {
        if (disposed) {
          return
        }

        setAttempt((current) => current + 1)
        setLastError(error instanceof Error ? error.message : t('startup.waiting'))
        retryHandle = window.setTimeout(checkHealth, 900)
      }
    }

    retryHandle = window.setTimeout(checkHealth, 0)

    return () => {
      disposed = true
      window.clearTimeout(retryHandle)
    }
  }, [t])

  if (isReady) {
    return children
  }

  return (
    <div className="startup-screen">
      <div className="startup-panel">
        <div className="startup-brand">
          <ThunderboltOutlined />
          <div>
            <div className="startup-title">{t('app.title')}</div>
            <div className="startup-subtitle">{t('startup.starting')}</div>
          </div>
        </div>
        <div className="startup-progress" aria-label={t('startup.aria')}>
          <div className="startup-progress-fill" />
        </div>
        <Typography.Text type="secondary">
          {attempt > 4 && lastError ? t('startup.waiting') : t('startup.preparing')}
        </Typography.Text>
      </div>
    </div>
  )
}

function RdpManagerApp() {
  const { message } = AntApp.useApp()
  const { language, setLanguage, t } = useI18n()
  const [screen, setScreen] = useState<Screen>('connections')
  const [connections, setConnections] = useState<Connection[]>([])
  const [groups, setGroups] = useState<Group[]>([])
  const [history, setHistory] = useState<HistoryItem[]>([])
  const [settings, setSettings] = useState<AppSettings | null>(null)
  const [monitorResult, setMonitorResult] = useState<MonitorDetectionResult | null>(null)
  const [searchDraft, setSearchDraft] = useState('')
  const [search, setSearch] = useState('')
  const [loading, setLoading] = useState(false)
  const [drawerOpen, setDrawerOpen] = useState(false)
  const [editingConnection, setEditingConnection] = useState<Connection | null>(null)
  const [testingId, setTestingId] = useState<string | null>(null)
  const [connectingId, setConnectingId] = useState<string | null>(null)
  const [terminalWorkspaceState, setTerminalWorkspaceState] =
    useState<TerminalWorkspaceState>(loadTerminalWorkspaceState)
  const [workspaceModalOpen, setWorkspaceModalOpen] = useState(false)
  const [workspaceNameDraft, setWorkspaceNameDraft] = useState('')
  const [historyFilter, setHistoryFilter] = useState<string | null>(null)
  const [groupName, setGroupName] = useState('')

  const refresh = useCallback(async () => {
    setLoading(true)
    try {
      const [connectionRows, groupRows, historyRows, appSettings] = await Promise.all([
        api.listConnections(search),
        api.listGroups(),
        api.listHistory(),
        api.getSettings(),
      ])
      setConnections(connectionRows)
      setGroups(groupRows)
      setHistory(historyRows)
      setSettings(appSettings)
    } catch (error) {
      message.error(error instanceof Error ? error.message : t('message.loadFailed'))
    } finally {
      setLoading(false)
    }
  }, [message, search, t])

  useEffect(() => {
    const refreshHandle = window.setTimeout(() => {
      void refresh()
    }, 0)

    return () => window.clearTimeout(refreshHandle)
  }, [refresh])

  useEffect(() => {
    const persistedState = {
      activeWorkspaceId: terminalWorkspaceState.activeWorkspaceId,
      workspaces: terminalWorkspaceState.workspaces.map((workspace) => ({
        id: workspace.id,
        name: workspace.name,
        layoutMode: workspace.layoutMode,
      })),
    }

    window.localStorage.setItem(terminalWorkspacesStorageKey, JSON.stringify(persistedState))
  }, [terminalWorkspaceState])

  const favoriteConnections = useMemo(() => connections.filter((connection) => connection.isFavorite), [connections])
  const recentConnectionIds = useMemo(() => {
    const seen = new Set<string>()
    return history
      .filter((item) => {
        if (seen.has(item.connectionId)) {
          return false
        }
        seen.add(item.connectionId)
        return true
      })
      .slice(0, 5)
  }, [history])

  const openCreateDrawer = () => {
    setEditingConnection(null)
    setDrawerOpen(true)
  }

  const openEditDrawer = (connection: Connection) => {
    setEditingConnection(connection)
    setDrawerOpen(true)
  }

  const saveConnection = async (values: UpsertConnectionRequest) => {
    if (editingConnection) {
      await api.updateConnection(editingConnection.id, values)
      message.success(t('connection.updated'))
    } else {
      await api.createConnection(values)
      message.success(t('connection.created'))
    }
    setDrawerOpen(false)
    await refresh()
  }

  const deleteConnection = (connection: Connection) => {
    Modal.confirm({
      title: t('modal.deleteConnection', { name: connection.name }),
      okButtonProps: { danger: true },
      okText: t('action.delete'),
      onOk: async () => {
        await api.deleteConnection(connection.id)
        message.success(t('connection.deleted'))
        await refresh()
      },
    })
  }

  const cloneConnection = (connection: Connection) => {
    Modal.confirm({
      title: t('clone.title', { name: connection.name }),
      content: connection.credentialKey
        ? t('clone.confirmWithSecret')
        : t('clone.confirmWithoutSecret'),
      okText: t('action.clone'),
      onOk: async () => {
        const cloned = await api.cloneConnection(connection.id)
        message.success(t('clone.created', { name: cloned.name }))
        await refresh()
      },
    })
  }

  const connect = async (connection: Connection, displayModeOverride?: DisplayMode) => {
    const display = connection.displaySettings
    const effectiveMode = displayModeOverride ?? display.displayMode
    if (effectiveMode === 'SelectedMonitors' && display.selectedMonitorIds.length === 0) {
      message.error(t('connection.fullscreenBlocked'))
      return
    }

    setConnectingId(connection.id)
    try {
      const result = await api.connect(connection.id, displayModeOverride)
      if (result.errorMessage) {
        message.error(result.errorMessage)
      } else {
        message.success(`RDP ${result.status.toLowerCase()}`)
      }
      await refresh()
    } catch (error) {
      message.error(error instanceof Error ? error.message : t('connection.rdpConnectFailed'))
    } finally {
      setConnectingId(null)
    }
  }

  const testPort = async (connection: Connection) => {
    setTestingId(connection.id)
    try {
      const result = await api.testPort(connection.id)
      if (result.isOpen) {
        message.success(`${result.host}:${result.port} is reachable`)
      } else {
        message.warning(result.errorMessage ?? `${result.host}:${result.port} is closed`)
      }
    } catch (error) {
      message.error(error instanceof Error ? error.message : t('connection.portTestFailed'))
    } finally {
      setTestingId(null)
    }
  }

  const openCreateWorkspaceModal = () => {
    setWorkspaceNameDraft(t('terminal.workspaceName', { index: terminalWorkspaceState.workspaces.length + 1 }))
    setWorkspaceModalOpen(true)
  }

  const createWorkspace = () => {
    const name = workspaceNameDraft.trim() || t('terminal.workspaceName', { index: terminalWorkspaceState.workspaces.length + 1 })
    const workspace = createTerminalWorkspace(name)

    setTerminalWorkspaceState((current) => {
      const normalized = normalizeTerminalWorkspaceState(current)
      return {
        workspaces: [...normalized.workspaces, workspace],
        activeWorkspaceId: workspace.id,
      }
    })
    setWorkspaceModalOpen(false)
    setScreen('terminals')
  }

  const setActiveWorkspace = (workspaceId: string) => {
    setTerminalWorkspaceState((current) =>
      current.workspaces.some((workspace) => workspace.id === workspaceId)
        ? { ...current, activeWorkspaceId: workspaceId }
        : current,
    )
  }

  const deleteWorkspace = (workspaceId: string) => {
    const workspace = terminalWorkspaceState.workspaces.find((item) => item.id === workspaceId)
    if (!workspace || terminalWorkspaceState.workspaces.length <= 1) {
      return
    }

    Modal.confirm({
      title: t('modal.deleteWorkspace', { name: workspace.name }),
      content: workspace.tabs.length > 0 ? t('modal.openSshSessionsClosed') : undefined,
      okButtonProps: { danger: true },
      okText: t('action.delete'),
      onOk: () => {
        setTerminalWorkspaceState((current) => {
          const nextWorkspaces = current.workspaces.filter((item) => item.id !== workspaceId)
          const fallbackWorkspace = nextWorkspaces[0] ?? createTerminalWorkspace()

          return {
            workspaces: nextWorkspaces.length > 0 ? nextWorkspaces : [fallbackWorkspace],
            activeWorkspaceId:
              current.activeWorkspaceId === workspaceId ? fallbackWorkspace.id : current.activeWorkspaceId,
          }
        })
      },
    })
  }

  const setWorkspaceActiveTab = (workspaceId: string, tabId: string) => {
    setTerminalWorkspaceState((current) => ({
      ...current,
      activeWorkspaceId: workspaceId,
      workspaces: current.workspaces.map((workspace) =>
        workspace.id === workspaceId && workspace.tabs.some((tab) => tab.id === tabId)
          ? { ...workspace, activeTabId: tabId }
          : workspace,
      ),
    }))
  }

  const setWorkspaceLayoutMode = (workspaceId: string, layoutMode: TerminalLayoutMode) => {
    setTerminalWorkspaceState((current) => ({
      ...current,
      workspaces: current.workspaces.map((workspace) =>
        workspace.id === workspaceId ? { ...workspace, layoutMode } : workspace,
      ),
    }))
  }

  const reorderWorkspace = (sourceWorkspaceId: string, targetWorkspaceId: string) => {
    setTerminalWorkspaceState((current) => ({
      ...current,
      workspaces: reorderById(current.workspaces, sourceWorkspaceId, targetWorkspaceId),
    }))
  }

  const openSshTerminal = (connection: Connection) => {
    if (connection.type !== 'Ssh') {
      message.error(t('connection.isNotSsh'))
      return
    }

    const tab: SshTerminalTab = {
      id: createClientId(connection.id),
      connectionId: connection.id,
      title: connection.name,
      subtitle: `${connection.username}@${connection.host}:${connection.port || 22}`,
    }

    setTerminalWorkspaceState((current) => {
      const normalized = normalizeTerminalWorkspaceState(current)
      return {
        ...normalized,
        workspaces: normalized.workspaces.map((workspace) =>
          workspace.id === normalized.activeWorkspaceId
            ? { ...workspace, tabs: [...workspace.tabs, tab], activeTabId: tab.id }
            : workspace,
        ),
      }
    })
    setScreen('terminals')
  }

  const closeSshTab = (workspaceId: string, tabId: string) => {
    setTerminalWorkspaceState((current) => ({
      ...current,
      workspaces: current.workspaces.map((workspace) => {
        if (workspace.id !== workspaceId) {
          return workspace
        }

        const closingIndex = workspace.tabs.findIndex((tab) => tab.id === tabId)
        const tabs = workspace.tabs.filter((tab) => tab.id !== tabId)
        const activeTabId =
          workspace.activeTabId === tabId
            ? tabs[Math.min(Math.max(closingIndex, 0), tabs.length - 1)]?.id ?? null
            : workspace.activeTabId

        return { ...workspace, tabs, activeTabId }
      }),
    }))
  }

  const duplicateSshTab = (workspaceId: string, tabId: string) => {
    setTerminalWorkspaceState((current) => {
      let duplicatedTabId: string | null = null

      const workspaces = current.workspaces.map((workspace) => {
        if (workspace.id !== workspaceId) {
          return workspace
        }

        const sourceIndex = workspace.tabs.findIndex((tab) => tab.id === tabId)
        const source = workspace.tabs[sourceIndex]
        if (!source) {
          return workspace
        }

        const duplicateCount = workspace.tabs.filter((tab) => tab.connectionId === source.connectionId).length + 1
        const duplicate: SshTerminalTab = {
          ...source,
          id: createClientId(source.connectionId),
          title: `${source.title} ${duplicateCount}`,
        }
        duplicatedTabId = duplicate.id

        const tabs = [...workspace.tabs]
        tabs.splice(sourceIndex + 1, 0, duplicate)
        return { ...workspace, tabs, activeTabId: duplicate.id }
      })

      if (!duplicatedTabId) {
        return current
      }

      setScreen('terminals')
      return { workspaces, activeWorkspaceId: workspaceId }
    })
  }

  const reorderSshTab = (workspaceId: string, sourceTabId: string, targetTabId: string) => {
    setTerminalWorkspaceState((current) => ({
      ...current,
      activeWorkspaceId: workspaceId,
      workspaces: current.workspaces.map((workspace) =>
        workspace.id === workspaceId
          ? { ...workspace, tabs: reorderById(workspace.tabs, sourceTabId, targetTabId), activeTabId: sourceTabId }
          : workspace,
      ),
    }))
  }

  const detectMonitors = async () => {
    const result = await api.detectMonitors()
    setMonitorResult(result)
    if (result.parsed) {
      message.success(t('message.monitorDetected', { count: result.monitors.length }))
    } else {
      message.warning(result.errorMessage ?? t('message.monitorOutputManual'))
    }
  }

  const showLogs = (connection: Connection) => {
    setHistoryFilter(connection.id)
    setScreen('history')
  }

  const saveSettings = async (values: Omit<AppSettings, 'binaryStatus'>) => {
    const updated = await api.updateSettings(values)
    setSettings(updated)
    message.success(t('message.settingsSaved'))
  }

  const createGroup = async () => {
    if (!groupName.trim()) {
      return
    }
    await api.createGroup(groupName.trim())
    setGroupName('')
    message.success(t('group.created'))
    await refresh()
  }

  const deleteGroup = (group: Group) => {
    Modal.confirm({
      title: t('modal.deleteGroup', { name: group.name }),
      okButtonProps: { danger: true },
      okText: t('action.delete'),
      onOk: async () => {
        await api.deleteGroup(group.id)
        message.success(t('group.deleted'))
        await refresh()
      },
    })
  }

  const menuItems: MenuProps['items'] = [
    { key: 'dashboard', icon: <AppstoreOutlined />, label: t('dashboard.title') },
    { key: 'connections', icon: <DesktopOutlined />, label: t('connection.title') },
    { key: 'terminals', icon: <CodeOutlined />, label: t('terminal.title') },
    { key: 'groups', icon: <FolderOpenOutlined />, label: t('group.title') },
    { key: 'settings', icon: <SettingOutlined />, label: t('settings.title') },
    { key: 'history', icon: <HistoryOutlined />, label: t('history.title') },
  ]

  return (
    <Layout className="app-shell">
      <Layout.Sider width={276} className="app-sider">
        <div className="brand">
          <ThunderboltOutlined />
          <div>
            <div className="brand-title">{t('app.title')}</div>
            <div className="brand-subtitle">{t('app.localLauncher')}</div>
          </div>
        </div>

        <Menu
          className="primary-menu"
          mode="inline"
          selectedKeys={[screen]}
          items={menuItems}
          onClick={({ key }) => setScreen(key as Screen)}
        />

        <Divider />
        <SidebarSection title={t('group.title')} emptyText={t('empty.groups')}>
          {groups.map((group) => (
            <button className="sidebar-row" key={group.id} onClick={() => setScreen('connections')}>
              <FolderOpenOutlined />
              <span>{group.name}</span>
            </button>
          ))}
        </SidebarSection>
        <SidebarSection title={t('sidebar.favorites')} emptyText={t('empty.favorites')}>
          {favoriteConnections.slice(0, 5).map((connection) => (
            <button className="sidebar-row" key={connection.id} onClick={() => openEditDrawer(connection)}>
              <StarFilled />
              <span>{connection.name}</span>
            </button>
          ))}
        </SidebarSection>
        <SidebarSection title={t('sidebar.recent')} emptyText={t('empty.history')}>
          {recentConnectionIds.map((item) => (
            <button
              className="sidebar-row"
              key={item.id}
              onClick={() => {
                setHistoryFilter(item.connectionId)
                setScreen('history')
              }}
            >
              <ClockCircleOutlined />
              <span>{item.connectionName ?? item.connectionId}</span>
            </button>
          ))}
        </SidebarSection>
      </Layout.Sider>

      <Layout>
        <Layout.Header className="app-header">
          <Input
            allowClear
            className="search-input"
            prefix={<SearchOutlined />}
            placeholder={t('connection.searchPlaceholder')}
            value={searchDraft}
            onChange={(event) => setSearchDraft(event.target.value)}
            onPressEnter={() => setSearch(searchDraft)}
          />
          <Space>
            <Select
              aria-label={t('label.language')}
              className="language-select"
              options={languageOptions}
              prefix={<GlobalOutlined />}
              value={language}
              onChange={setLanguage}
            />
            <Button icon={<ReloadOutlined />} onClick={refresh}>
              {t('action.refresh')}
            </Button>
            <Button type="primary" icon={<PlusOutlined />} onClick={openCreateDrawer}>
              {t('action.newConnection')}
            </Button>
          </Space>
        </Layout.Header>

        <Layout.Content className="app-content">
          {screen === 'dashboard' && (
            <Dashboard connections={connections} groups={groups} history={history} settings={settings} />
          )}
          {screen === 'connections' && (
            <ConnectionsScreen
              connections={connections}
              loading={loading}
              onEdit={openEditDrawer}
              onDelete={deleteConnection}
              onClone={cloneConnection}
              onConnect={connect}
              onTestPort={testPort}
              onOpenSshTerminal={openSshTerminal}
              onShowLogs={showLogs}
              testingId={testingId}
              connectingId={connectingId}
            />
          )}
          <div className="terminal-host" hidden={screen !== 'terminals'}>
            <SshTerminalsScreen
              workspaces={terminalWorkspaceState.workspaces}
              activeWorkspaceId={terminalWorkspaceState.activeWorkspaceId}
              onActiveWorkspaceChange={setActiveWorkspace}
              onCreateWorkspace={openCreateWorkspaceModal}
              onDeleteWorkspace={deleteWorkspace}
              onReorderWorkspace={reorderWorkspace}
              onActiveTabChange={setWorkspaceActiveTab}
              onLayoutModeChange={setWorkspaceLayoutMode}
              onDuplicateTab={duplicateSshTab}
              onCloseTab={closeSshTab}
              onReorderTab={reorderSshTab}
            />
          </div>
          {screen === 'groups' && (
            <GroupsScreen
              groups={groups}
              groupName={groupName}
              setGroupName={setGroupName}
              onCreate={createGroup}
              onDelete={deleteGroup}
            />
          )}
          {screen === 'settings' && settings && <SettingsScreen settings={settings} onSave={saveSettings} />}
          {screen === 'history' && (
            <HistoryScreen
              history={history}
              filterConnectionId={historyFilter}
              onClearFilter={() => setHistoryFilter(null)}
            />
          )}
        </Layout.Content>
      </Layout>

      <ConnectionDrawer
        open={drawerOpen}
        connection={editingConnection}
        groups={groups}
        settings={settings}
        monitorResult={monitorResult}
        onClose={() => setDrawerOpen(false)}
        onSave={saveConnection}
        onDetectMonitors={detectMonitors}
        onConnect={editingConnection ? (override) => connect(editingConnection, override) : undefined}
        onTestPort={editingConnection ? () => testPort(editingConnection) : undefined}
        onOpenSshTerminal={editingConnection ? () => openSshTerminal(editingConnection) : undefined}
        onShowLogs={editingConnection ? () => showLogs(editingConnection) : undefined}
      />
      <Modal
        title={t('terminal.newWorkspace')}
        open={workspaceModalOpen}
        okText={t('action.create')}
        onOk={createWorkspace}
        onCancel={() => setWorkspaceModalOpen(false)}
      >
        <Input
          autoFocus
          value={workspaceNameDraft}
          placeholder={t('terminal.workspaceNamePlaceholder')}
          onChange={(event) => setWorkspaceNameDraft(event.target.value)}
          onPressEnter={createWorkspace}
        />
      </Modal>
    </Layout>
  )
}

function SidebarSection({ title, emptyText, children }: { title: string; emptyText: string; children: React.ReactNode }) {
  const hasChildren = Array.isArray(children) ? children.length > 0 : Boolean(children)
  return (
    <div className="sidebar-section">
      <div className="sidebar-title">{title}</div>
      {hasChildren ? children : <div className="sidebar-empty">{emptyText}</div>}
    </div>
  )
}

function Dashboard({
  connections,
  groups,
  history,
  settings,
}: {
  connections: Connection[]
  groups: Group[]
  history: HistoryItem[]
  settings: AppSettings | null
}) {
  const { t } = useI18n()
  const lastRun = history[0]
  return (
    <div className="screen">
      <ScreenTitle title={t('dashboard.title')} subtitle={t('dashboard.subtitle')} />
      <Row gutter={[16, 16]}>
        <Col xs={24} md={6}>
          <div className="metric-panel">
            <Statistic title={t('connection.title')} value={connections.length} prefix={<DesktopOutlined />} />
          </div>
        </Col>
        <Col xs={24} md={6}>
          <div className="metric-panel">
            <Statistic title={t('sidebar.favorites')} value={connections.filter((item) => item.isFavorite).length} prefix={<StarFilled />} />
          </div>
        </Col>
        <Col xs={24} md={6}>
          <div className="metric-panel">
            <Statistic title={t('group.title')} value={groups.length} prefix={<FolderOpenOutlined />} />
          </div>
        </Col>
        <Col xs={24} md={6}>
          <div className="metric-panel">
            <Statistic
              title={t('dashboard.freeRdp')}
              value={settings?.binaryStatus.isFound ? t('status.ready') : t('status.missing')}
              prefix={settings?.binaryStatus.isFound ? <CheckCircleOutlined /> : <SettingOutlined />}
            />
          </div>
        </Col>
      </Row>

      <div className="section-panel">
        <Typography.Title level={4}>{t('dashboard.recentLaunch')}</Typography.Title>
        {lastRun ? (
          <Space direction="vertical" size={8} className="full-width">
            <Space wrap>
              <Tag color={statusColor(lastRun.status)}>{lastRun.status}</Tag>
              <Typography.Text>{lastRun.connectionName ?? lastRun.connectionId}</Typography.Text>
              <Typography.Text type="secondary">{formatDate(lastRun.startedAt)}</Typography.Text>
            </Space>
            <Typography.Text code className="command-preview">
              {lastRun.commandPreview || lastRun.errorMessage}
            </Typography.Text>
          </Space>
        ) : (
          <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={t('dashboard.noLaunches')} />
        )}
      </div>
    </div>
  )
}

function ConnectionsScreen({
  connections,
  loading,
  onEdit,
  onDelete,
  onClone,
  onConnect,
  onTestPort,
  onOpenSshTerminal,
  onShowLogs,
  testingId,
  connectingId,
}: {
  connections: Connection[]
  loading: boolean
  onEdit: (connection: Connection) => void
  onDelete: (connection: Connection) => void
  onClone: (connection: Connection) => void
  onConnect: (connection: Connection, displayModeOverride?: DisplayMode) => void
  onTestPort: (connection: Connection) => void
  onOpenSshTerminal: (connection: Connection) => void
  onShowLogs: (connection: Connection) => void
  testingId: string | null
  connectingId: string | null
}) {
  const { t } = useI18n()
  const columns: TableProps<Connection>['columns'] = [
    {
      title: t('common.name'),
      dataIndex: 'name',
      render: (_, connection) => (
        <Space>
          {connection.isFavorite ? <StarFilled className="favorite-icon" /> : <StarOutlined className="muted-icon" />}
          <Button type="link" className="link-button" onClick={() => onEdit(connection)}>
            {connection.name}
          </Button>
        </Space>
      ),
    },
    {
      title: t('common.type'),
      dataIndex: 'type',
      width: 90,
      render: (type: ConnectionType | undefined) => <Tag color={type === 'Ssh' ? 'geekblue' : 'green'}>{connectionTypeLabel(type ?? 'Rdp')}</Tag>,
    },
    {
      title: t('common.host'),
      render: (_, connection) => (
        <Space direction="vertical" size={0}>
          <Typography.Text>{connection.host}:{connection.port}</Typography.Text>
          <Typography.Text type="secondary">{connection.username}</Typography.Text>
        </Space>
      ),
    },
    {
      title: t('connection.display'),
      render: (_, connection) => (
        <Space wrap>
          {connection.type === 'Ssh' ? (
            <>
              <Typography.Text type="secondary">{t('terminal.title')}</Typography.Text>
              <Tag>{sshAuthenticationLabel(connection.sshAuthenticationType ?? 'Password', t)}</Tag>
            </>
          ) : (
            <>
              <Tag>{displayModeLabel(connection.displaySettings.displayMode, t)}</Tag>
              {connection.displaySettings.displayMode === 'SelectedMonitors' && (
                <Tag color="blue">{connection.displaySettings.selectedMonitorIds.join(', ') || 'none'}</Tag>
              )}
            </>
          )}
        </Space>
      ),
    },
    {
      title: t('common.group'),
      dataIndex: 'groupName',
      render: (groupName) => groupName ? <Tag>{groupName}</Tag> : <Typography.Text type="secondary">{t('status.ungrouped')}</Typography.Text>,
    },
    {
      title: t('common.tags'),
      render: (_, connection) => (
        <Space size={[4, 4]} wrap>
          {connection.tags.slice(0, 3).map((tag) => (
            <Tag key={tag}>{tag}</Tag>
          ))}
        </Space>
      ),
    },
    {
      title: t('connection.actions'),
      width: 410,
      render: (_, connection) => (
        <Space wrap>
          {connection.type === 'Ssh' ? (
            <Tooltip title={t('action.sshTerminal')}>
              <Button
                type="primary"
                icon={<CodeOutlined />}
                onClick={() => onOpenSshTerminal(connection)}
              />
            </Tooltip>
          ) : (
            <>
              <Tooltip title={t('action.connect')}>
                <Button
                  type="primary"
                  icon={<PlayCircleOutlined />}
                  loading={connectingId === connection.id}
                  disabled={
                    connection.displaySettings.displayMode === 'SelectedMonitors' &&
                    connection.displaySettings.selectedMonitorIds.length === 0
                  }
                  onClick={() => onConnect(connection)}
                />
              </Tooltip>
              <Button onClick={() => onConnect(connection, 'Fullscreen')}>{t('action.fullscreen')}</Button>
            </>
          )}
          <Tooltip title={t('action.testPort')}>
            <Button icon={<WifiOutlined />} loading={testingId === connection.id} onClick={() => onTestPort(connection)} />
          </Tooltip>
          {connection.type !== 'Ssh' && (
            <Tooltip title={t('action.showLastLogs')}>
              <Button icon={<HistoryOutlined />} onClick={() => onShowLogs(connection)} />
            </Tooltip>
          )}
          <Tooltip title={t('action.edit')}>
            <Button icon={<EditOutlined />} onClick={() => onEdit(connection)} />
          </Tooltip>
          <Tooltip title={t('action.clone')}>
            <Button icon={<CopyOutlined />} onClick={() => onClone(connection)} />
          </Tooltip>
          <Tooltip title={t('action.delete')}>
            <Button danger icon={<DeleteOutlined />} onClick={() => onDelete(connection)} />
          </Tooltip>
        </Space>
      ),
    },
  ]

  return (
    <div className="screen">
      <ScreenTitle title={t('connection.title')} subtitle={t('connection.tableSubtitle')} />
      <Table
        rowKey="id"
        loading={loading}
        columns={columns}
        dataSource={connections}
        pagination={{ pageSize: 10 }}
        scroll={{ x: 1180 }}
      />
    </div>
  )
}

function SshTerminalsScreen({
  workspaces,
  activeWorkspaceId,
  onActiveWorkspaceChange,
  onCreateWorkspace,
  onDeleteWorkspace,
  onReorderWorkspace,
  onActiveTabChange,
  onLayoutModeChange,
  onDuplicateTab,
  onCloseTab,
  onReorderTab,
}: {
  workspaces: SshTerminalWorkspace[]
  activeWorkspaceId: string
  onActiveWorkspaceChange: (workspaceId: string) => void
  onCreateWorkspace: () => void
  onDeleteWorkspace: (workspaceId: string) => void
  onReorderWorkspace: (sourceWorkspaceId: string, targetWorkspaceId: string) => void
  onActiveTabChange: (workspaceId: string, tabId: string) => void
  onLayoutModeChange: (workspaceId: string, mode: TerminalLayoutMode) => void
  onDuplicateTab: (workspaceId: string, tabId: string) => void
  onCloseTab: (workspaceId: string, tabId: string) => void
  onReorderTab: (workspaceId: string, sourceTabId: string, targetTabId: string) => void
}) {
  const { t } = useI18n()
  const [draggingWorkspaceId, setDraggingWorkspaceId] = useState<string | null>(null)
  const [draggingTab, setDraggingTab] = useState<{ workspaceId: string; tabId: string } | null>(null)
  const activeWorkspace = workspaces.find((workspace) => workspace.id === activeWorkspaceId) ?? workspaces[0] ?? null
  const activeWorkspaceTabId = activeWorkspace
    ? activeWorkspace.tabs.some((tab) => tab.id === activeWorkspace.activeTabId)
      ? activeWorkspace.activeTabId
      : activeWorkspace.tabs[0]?.id ?? null
    : null
  const activeLayoutMode = activeWorkspace?.layoutMode ?? 'tabs'

  return (
    <div className="screen terminals-screen">
      <ScreenTitle
        title={t('terminal.title')}
        subtitle={t('terminal.liveSubtitle')}
        extra={
          <Space wrap>
            <Segmented
              size="small"
              options={localizedKeyOptions(terminalLayoutOptions, t)}
              value={activeLayoutMode}
              disabled={!activeWorkspace}
              onChange={(value) => activeWorkspace && onLayoutModeChange(activeWorkspace.id, value as TerminalLayoutMode)}
            />
            <Button
              size="small"
              icon={<CopyOutlined />}
              disabled={!activeWorkspace || !activeWorkspaceTabId}
              onClick={() => activeWorkspace && activeWorkspaceTabId && onDuplicateTab(activeWorkspace.id, activeWorkspaceTabId)}
            >
              {t('action.duplicate')}
            </Button>
          </Space>
        }
      />
      <div className="terminal-workspace-bar">
        {workspaces.map((workspace) => {
          const isActive = workspace.id === activeWorkspace?.id
          const isDragging = draggingWorkspaceId === workspace.id
          return (
            <button
              className={`terminal-workspace-chip ${isActive ? 'terminal-workspace-chip-active' : ''} ${
                isDragging ? 'terminal-workspace-chip-dragging' : ''
              }`}
              draggable
              key={workspace.id}
              type="button"
              onClick={() => onActiveWorkspaceChange(workspace.id)}
              onDragStart={(event) => {
                event.dataTransfer.effectAllowed = 'move'
                setDraggingWorkspaceId(workspace.id)
              }}
              onDragOver={(event) => event.preventDefault()}
              onDrop={(event) => {
                event.preventDefault()
                if (draggingWorkspaceId) {
                  onReorderWorkspace(draggingWorkspaceId, workspace.id)
                }
                setDraggingWorkspaceId(null)
              }}
              onDragEnd={() => setDraggingWorkspaceId(null)}
            >
              <span>{workspace.name}</span>
              <small>
                {t(workspace.tabs.length === 1 ? 'terminal.workspaceTabCountOne' : 'terminal.workspaceTabCount', {
                  count: workspace.tabs.length,
                })}
              </small>
            </button>
          )
        })}
        <Button size="small" icon={<PlusOutlined />} onClick={onCreateWorkspace}>
          {t('action.workspace')}
        </Button>
        <Button
          danger
          disabled={!activeWorkspace || workspaces.length <= 1}
          icon={<DeleteOutlined />}
          size="small"
          onClick={() => activeWorkspace && onDeleteWorkspace(activeWorkspace.id)}
        >
          {t('action.deleteWorkspace')}
        </Button>
      </div>
      {workspaces.map((workspace) => {
        const effectiveActiveTabId = workspace.tabs.some((tab) => tab.id === workspace.activeTabId)
          ? workspace.activeTabId
          : workspace.tabs[0]?.id ?? null
        const layoutMode = workspace.layoutMode

        return (
          <div className="terminal-workspace-frame" hidden={workspace.id !== activeWorkspaceId} key={workspace.id}>
            {workspace.tabs.length === 0 ? (
              <div className="section-panel terminal-empty-panel">
                <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={t('terminal.noTabsInWorkspace')} />
              </div>
            ) : (
              <>
                <div className="terminal-dock">
                  {workspace.tabs.map((tab) => {
                    const isActive = tab.id === effectiveActiveTabId
                    const isDragging = draggingTab?.workspaceId === workspace.id && draggingTab.tabId === tab.id
                    return (
                      <div
                        className={`terminal-tab ${isActive ? 'terminal-tab-active' : ''} ${
                          isDragging ? 'terminal-tab-dragging' : ''
                        }`}
                        draggable
                        key={tab.id}
                        onDragStart={(event) => {
                          event.dataTransfer.effectAllowed = 'move'
                          setDraggingTab({ workspaceId: workspace.id, tabId: tab.id })
                        }}
                        onDragOver={(event) => event.preventDefault()}
                        onDrop={(event) => {
                          event.preventDefault()
                          if (draggingTab?.workspaceId === workspace.id) {
                            onReorderTab(workspace.id, draggingTab.tabId, tab.id)
                          }
                          setDraggingTab(null)
                        }}
                        onDragEnd={() => setDraggingTab(null)}
                      >
                        <button
                          className="terminal-tab-main"
                          type="button"
                          onClick={() => onActiveTabChange(workspace.id, tab.id)}
                        >
                          <span>{tab.title}</span>
                          <small>{tab.subtitle}</small>
                        </button>
                        <Tooltip title={t('action.duplicate')}>
                          <Button
                            size="small"
                            type="text"
                            icon={<CopyOutlined />}
                            onClick={() => onDuplicateTab(workspace.id, tab.id)}
                          />
                        </Tooltip>
                        <Tooltip title={t('action.close')}>
                          <Button
                            size="small"
                            type="text"
                            danger
                            icon={<DeleteOutlined />}
                            onClick={() => onCloseTab(workspace.id, tab.id)}
                          />
                        </Tooltip>
                      </div>
                    )
                  })}
                </div>
                <div className={`terminal-workspace terminal-workspace-${layoutMode}`}>
                  {workspace.tabs.map((tab) => {
                    const isActive = tab.id === effectiveActiveTabId
                    const hidden = layoutMode === 'tabs' && !isActive
                    return (
                      <div className="terminal-pane" hidden={hidden} key={tab.id}>
                        {layoutMode !== 'tabs' && (
                          <div className={`terminal-pane-title ${isActive ? 'terminal-pane-title-active' : ''}`}>
                            <button type="button" onClick={() => onActiveTabChange(workspace.id, tab.id)}>
                              <span>{tab.title}</span>
                              <small>{tab.subtitle}</small>
                            </button>
                          </div>
                        )}
                        <SshTerminalPanel
                          tab={tab}
                          compact={layoutMode !== 'tabs'}
                          isActive={isActive}
                          onActivate={() => onActiveTabChange(workspace.id, tab.id)}
                        />
                      </div>
                    )
                  })}
                </div>
              </>
            )}
          </div>
        )
      })}
    </div>
  )
}

function SshTerminalPanel({
  tab,
  compact = false,
  isActive,
  onActivate,
}: {
  tab: SshTerminalTab
  compact?: boolean
  isActive: boolean
  onActivate: () => void
}) {
  const { t } = useI18n()
  const [output, setOutput] = useState('')
  const [status, setStatus] = useState<'connecting' | 'connected' | 'closed' | 'error'>('connecting')
  const [sessionKey, setSessionKey] = useState(0)
  const socketRef = useRef<WebSocket | null>(null)
  const terminalRef = useRef<HTMLDivElement | null>(null)
  const outputRef = useRef<HTMLPreElement | null>(null)

  const appendOutput = useCallback((text: string) => {
    setOutput((current) => {
      const next = appendTerminalOutput(current, text)
      return next.length > maxTerminalBufferLength ? next.slice(next.length - maxTerminalBufferLength) : next
    })
  }, [])

  const sendInput = useCallback((value: string) => {
    const socket = socketRef.current
    if (!value || socket?.readyState !== WebSocket.OPEN) {
      return
    }
    socket.send(value)
  }, [])

  useEffect(() => {
    let disposed = false
    let socket: WebSocket | null = null

    const connect = async () => {
      setStatus('connecting')
      setOutput(`${t('terminal.opening', { target: tab.subtitle })}\n`)

      try {
        const runtime = await api.runtime()
        if (disposed) {
          return
        }

        socket = new WebSocket(buildSshWebSocketUrl(runtime.apiBaseUrl, tab.connectionId))
        socketRef.current = socket

        socket.onopen = () => {
          setStatus('connected')
          terminalRef.current?.focus()
        }

        socket.onmessage = (event) => {
          appendOutput(typeof event.data === 'string' ? event.data : '')
        }

        socket.onerror = () => {
          setStatus('error')
          appendOutput(`\n${t('terminal.socketError')}\n`)
        }

        socket.onclose = () => {
          if (!disposed) {
            setStatus((current) => (current === 'error' ? 'error' : 'closed'))
            appendOutput(`\n${t('terminal.sessionClosed')}\n`)
          }
        }
      } catch (error) {
        if (!disposed) {
          setStatus('error')
          appendOutput(t('terminal.failedOpen', { error: error instanceof Error ? error.message : 'Unknown error' }) + '\n')
        }
      }
    }

    void connect()

    return () => {
      disposed = true
      socket?.close()
      if (socketRef.current === socket) {
        socketRef.current = null
      }
    }
  }, [appendOutput, sessionKey, tab.connectionId, tab.subtitle, t])

  useEffect(() => {
    outputRef.current?.scrollTo({ top: outputRef.current.scrollHeight })
  }, [output])

  const handleKeyDown = (event: React.KeyboardEvent<HTMLDivElement>) => {
    if (event.metaKey) {
      return
    }

    const sequence = terminalKeySequence(event)
    if (sequence === null) {
      return
    }

    event.preventDefault()
    sendInput(sequence)
  }

  const handlePaste = (event: React.ClipboardEvent<HTMLDivElement>) => {
    const text = event.clipboardData.getData('text/plain')
    if (!text) {
      return
    }

    event.preventDefault()
    sendInput(text)
  }

  const disconnect = () => {
    socketRef.current?.close()
    setStatus('closed')
  }

  const reconnect = () => {
    socketRef.current?.close()
    setSessionKey((current) => current + 1)
  }

  return (
    <div className={`terminal-panel ${compact ? 'terminal-panel-compact' : ''} ${isActive ? 'terminal-panel-active' : ''}`}>
      <div className="terminal-toolbar">
        <Space wrap>
          <Tag color={terminalStatusColor(status)}>{terminalStatusLabel(status, t)}</Tag>
          <Typography.Text>{tab.subtitle}</Typography.Text>
        </Space>
        <Space>
          <Button size="small" onClick={reconnect}>
            {t('action.reconnect')}
          </Button>
          <Button size="small" onClick={disconnect}>
            {t('action.disconnect')}
          </Button>
        </Space>
      </div>
      <div
        className="terminal-surface"
        ref={terminalRef}
        tabIndex={0}
        onClick={() => {
          onActivate()
          terminalRef.current?.focus()
        }}
        onFocus={onActivate}
        onKeyDown={handleKeyDown}
        onPaste={handlePaste}
      >
        <pre ref={outputRef}>{output}</pre>
      </div>
    </div>
  )
}

function GroupsScreen({
  groups,
  groupName,
  setGroupName,
  onCreate,
  onDelete,
}: {
  groups: Group[]
  groupName: string
  setGroupName: (value: string) => void
  onCreate: () => void
  onDelete: (group: Group) => void
}) {
  const { t } = useI18n()
  const columns: TableProps<Group>['columns'] = [
    { title: t('common.name'), dataIndex: 'name' },
    { title: t('common.created'), dataIndex: 'createdAt', render: (value) => formatDate(value) },
    {
      title: t('connection.actions'),
      width: 120,
      render: (_, group) => (
        <Button danger icon={<DeleteOutlined />} onClick={() => onDelete(group)}>
          {t('action.delete')}
        </Button>
      ),
    },
  ]

  return (
    <div className="screen">
      <ScreenTitle title={t('group.title')} subtitle={t('group.subtitle')} />
      <div className="toolbar-panel">
        <Input
          placeholder={t('group.namePlaceholder')}
          value={groupName}
          onChange={(event) => setGroupName(event.target.value)}
          onPressEnter={onCreate}
        />
        <Button type="primary" icon={<PlusOutlined />} onClick={onCreate}>
          {t('action.add')}
        </Button>
      </div>
      <Table rowKey="id" columns={columns} dataSource={groups} pagination={false} />
    </div>
  )
}

function SettingsScreen({
  settings,
  onSave,
}: {
  settings: AppSettings
  onSave: (values: Omit<AppSettings, 'binaryStatus'>) => Promise<void>
}) {
  const { language, setLanguage, t } = useI18n()
  const [form] = Form.useForm<Omit<AppSettings, 'binaryStatus'>>()
  const binaryName = Form.useWatch('freeRdpBinaryName', form)

  useEffect(() => {
    form.setFieldsValue(settings)
  }, [form, settings])

  return (
    <div className="screen settings-screen">
      <ScreenTitle title={t('settings.title')} subtitle={t('settings.subtitle')} />
      <div className="settings-form">
        <Row gutter={16}>
          <Col xs={24} md={12}>
            <Space direction="vertical" size={6} className="full-width">
              <Typography.Text>{t('label.language')}</Typography.Text>
              <Select
                className="language-select-wide"
                options={languageOptions}
                value={language}
                onChange={setLanguage}
              />
            </Space>
          </Col>
        </Row>
      </div>
      <Form form={form} layout="vertical" onFinish={onSave} className="settings-form">
        <Row gutter={16}>
          <Col xs={24} md={12}>
            <Form.Item label={t('settings.freeRdpBinary')} name="freeRdpBinaryName" rules={[{ required: true }]}>
              <Select
                options={[
                  { value: 'auto', label: t('binary.autoDetect') },
                  { value: 'MacFreeRDP', label: 'MacFreeRDP' },
                  { value: 'sdl-freerdp', label: 'sdl-freerdp' },
                  { value: 'wfreerdp.exe', label: 'wfreerdp.exe' },
                  { value: 'xfreerdp', label: 'xfreerdp' },
                  { value: 'custom', label: t('binary.customPath') },
                ]}
              />
            </Form.Item>
          </Col>
          <Col xs={24} md={12}>
            <Form.Item label={t('binary.customPath')} name="customBinaryPath">
              <Input disabled={binaryName !== 'custom'} placeholder="/opt/homebrew/bin/sdl-freerdp" />
            </Form.Item>
          </Col>
        </Row>
        <Row gutter={16}>
          <Col xs={24} md={12}>
            <Form.Item label={t('settings.frontendUrl')} name="frontendUrl" rules={[{ required: true }]}>
              <Input />
            </Form.Item>
          </Col>
          <Col xs={24} md={12}>
            <Form.Item label={t('settings.openBrowserOnStart')} name="openBrowserOnStart" valuePropName="checked">
              <Switch />
            </Form.Item>
          </Col>
        </Row>
        <Button type="primary" htmlType="submit">
          {t('action.save')}
        </Button>
      </Form>

      <div className="section-panel">
        <Alert
          type={settings.binaryStatus.isFound ? 'success' : 'warning'}
          showIcon
          message={settings.binaryStatus.isFound ? t('settings.binaryFound') : t('settings.binaryMissing')}
          description={settings.binaryStatus.executablePath ?? settings.binaryStatus.installHint}
        />
        {settings.binaryStatus.checkedPaths.length > 0 && (
          <Typography.Paragraph className="path-list">
            {settings.binaryStatus.checkedPaths.slice(0, 8).map((path) => (
              <Typography.Text code key={path}>
                {path}
              </Typography.Text>
            ))}
          </Typography.Paragraph>
        )}
      </div>
    </div>
  )
}

function HistoryScreen({
  history,
  filterConnectionId,
  onClearFilter,
}: {
  history: HistoryItem[]
  filterConnectionId: string | null
  onClearFilter: () => void
}) {
  const { t } = useI18n()
  const filtered = filterConnectionId ? history.filter((item) => item.connectionId === filterConnectionId) : history
  const columns: TableProps<HistoryItem>['columns'] = [
    { title: t('common.started'), dataIndex: 'startedAt', width: 190, render: (value) => formatDate(value) },
    { title: t('connection.title'), dataIndex: 'connectionName', render: (value, row) => value ?? row.connectionId },
    { title: t('common.pid'), dataIndex: 'processId', width: 90, render: (value) => value ?? '-' },
    { title: t('common.status'), dataIndex: 'status', width: 120, render: (status) => <Tag color={statusColor(status)}>{status}</Tag> },
    { title: t('common.exit'), dataIndex: 'exitCode', width: 90, render: (value) => value ?? '-' },
    {
      title: t('history.commandPreview'),
      dataIndex: 'commandPreview',
      render: (value) => (
        <Typography.Text code copyable className="command-preview">
          {value || '-'}
        </Typography.Text>
      ),
    },
    { title: t('common.error'), dataIndex: 'errorMessage', render: (value) => value ? <Typography.Text type="danger">{value}</Typography.Text> : '-' },
  ]

  return (
    <div className="screen">
      <ScreenTitle
        title={t('history.title')}
        subtitle={filterConnectionId ? t('history.filteredSubtitle') : t('history.recentSubtitle')}
        extra={filterConnectionId ? <Button onClick={onClearFilter}>{t('action.clearFilter')}</Button> : null}
      />
      <Table rowKey="id" columns={columns} dataSource={filtered} pagination={{ pageSize: 10 }} scroll={{ x: 1120 }} />
    </div>
  )
}

function ConnectionDrawer({
  open,
  connection,
  groups,
  settings,
  monitorResult,
  onClose,
  onSave,
  onDetectMonitors,
  onConnect,
  onTestPort,
  onOpenSshTerminal,
  onShowLogs,
}: {
  open: boolean
  connection: Connection | null
  groups: Group[]
  settings: AppSettings | null
  monitorResult: MonitorDetectionResult | null
  onClose: () => void
  onSave: (values: UpsertConnectionRequest) => Promise<void>
  onDetectMonitors: () => Promise<void>
  onConnect?: (displayModeOverride?: DisplayMode) => void
  onTestPort?: () => void
  onOpenSshTerminal?: () => void
  onShowLogs?: () => void
}) {
  const { message } = AntApp.useApp()
  const { t } = useI18n()
  const [form] = Form.useForm<UpsertConnectionRequest>()
  const [saving, setSaving] = useState(false)
  const [manualMonitorId, setManualMonitorId] = useState<number | null>(null)
  const values = Form.useWatch([], form) as UpsertConnectionRequest | undefined
  const connectionType = Form.useWatch('type', form) as ConnectionType | undefined
  const sshAuthenticationType = Form.useWatch('sshAuthenticationType', form) as SshAuthenticationType | undefined
  const displayMode = Form.useWatch(['displaySettings', 'displayMode'], form) as DisplayMode | undefined
  const resolutionMode = Form.useWatch(['displaySettings', 'resolutionMode'], form) as ResolutionMode | undefined
  const [selectedMonitorIds, setSelectedMonitorIds] = useState<number[]>([])
  const effectiveConnectionType = connectionType ?? 'Rdp'
  const isRdpConnection = effectiveConnectionType === 'Rdp'
  const effectiveSshAuthenticationType = sshAuthenticationType ?? 'Password'
  const savedConnectionType = connection?.type ?? 'Rdp'
  const isSavedRdpConnection = savedConnectionType !== 'Ssh'

  useEffect(() => {
    if (!open) {
      return
    }

    const formHandle = window.setTimeout(() => {
      const formValues = connection ? connectionToForm(connection) : defaultConnectionForm
      form.setFieldsValue(formValues)
      setSelectedMonitorIds(formValues.displaySettings.selectedMonitorIds ?? [])
    }, 0)

    return () => window.clearTimeout(formHandle)
  }, [connection, form, open])

  const monitors = useMemo(() => {
    const detected = monitorResult?.monitors ?? []
    const selectedAsMonitors = selectedMonitorIds
      .filter((id) => !detected.some((monitor) => monitor.id === id))
      .map(createManualMonitor)

    return sortMonitorsLeftToRight([...detected, ...selectedAsMonitors])
  }, [monitorResult?.monitors, selectedMonitorIds])
  const selectedMonitorIdsInOrder = useMemo(
    () => sortMonitorIdsLeftToRight(selectedMonitorIds, monitors),
    [monitors, selectedMonitorIds],
  )

  const previewValues = useMemo(() => {
    const normalized = normalizeConnectionPayload(values ?? defaultConnectionForm)
    return {
      ...normalized,
      displaySettings: {
        ...normalized.displaySettings,
        selectedMonitorIds: selectedMonitorIdsInOrder,
      },
    }
  }, [selectedMonitorIdsInOrder, values])
  const preview = buildCommandPreview(previewValues, settings)
  const selectedMonitorModeBlocked = isRdpConnection && displayMode === 'SelectedMonitors' && selectedMonitorIdsInOrder.length === 0

  const submit = async () => {
    setSaving(true)
    try {
      const formValues = await form.validateFields()
      const payload = normalizeConnectionPayload(formValues)
      payload.displaySettings.selectedMonitorIds = selectedMonitorIdsInOrder
      await onSave(payload)
    } finally {
      setSaving(false)
    }
  }

  const syncSelectedMonitorIds = (next: number[]) => {
    const sorted = sortMonitorIdsLeftToRight(next, monitors)
    setSelectedMonitorIds(sorted)
    form.setFieldValue(['displaySettings', 'selectedMonitorIds'], sorted)
  }

  const toggleMonitor = (id: number, checked: boolean) => {
    const next = checked ? [...selectedMonitorIds.filter((item) => item !== id), id] : selectedMonitorIds.filter((item) => item !== id)
    syncSelectedMonitorIds(next)
  }

  const addManualMonitor = () => {
    if (manualMonitorId === null || manualMonitorId < 0) {
      return
    }
    toggleMonitor(manualMonitorId, true)
    setManualMonitorId(null)
  }

  const copyPreview = async () => {
    await navigator.clipboard.writeText(preview)
    message.success(t('connection.commandCopied'))
  }

  const changeConnectionType = (type: ConnectionType) => {
    const currentPort = form.getFieldValue('port') as number | undefined
    form.setFieldValue('type', type)

    if (type === 'Ssh' && (!currentPort || currentPort === 3389)) {
      form.setFieldValue('port', 22)
      return
    }

    if (type === 'Rdp' && (!currentPort || currentPort === 22)) {
      form.setFieldValue('port', 3389)
    }
  }

  const allTabItems: TabsProps['items'] = [
    {
      key: 'general',
      label: t('drawer.general'),
      children: (
        <Row gutter={16}>
          <Col span={24}>
            <Form.Item label={t('drawer.connectionType')} name="type">
              <Segmented block options={localizedConnectionTypeOptions()} onChange={(value) => changeConnectionType(value as ConnectionType)} />
            </Form.Item>
          </Col>
          <Col span={24}>
            <Form.Item label={t('common.name')} name="name" rules={[{ required: true }]}>
              <Input />
            </Form.Item>
          </Col>
          <Col xs={24} md={16}>
            <Form.Item label={t('common.host')} name="host" rules={[{ required: true }]}>
              <Input placeholder="192.168.1.50" />
            </Form.Item>
          </Col>
          <Col xs={24} md={8}>
            <Form.Item label={t('common.port')} name="port" rules={[{ required: true }]}>
              <InputNumber className="full-width" min={1} max={65535} />
            </Form.Item>
          </Col>
          {isRdpConnection && (
            <Col xs={24} md={12}>
              <Form.Item label={t('drawer.domain')} name="domain">
                <Input />
              </Form.Item>
            </Col>
          )}
          <Col xs={24} md={12}>
            <Form.Item label={t('drawer.username')} name="username" rules={[{ required: true }]}>
              <Input />
            </Form.Item>
          </Col>
          {!isRdpConnection && (
            <Col xs={24} md={12}>
              <Form.Item label={t('drawer.sshAuthentication')} name="sshAuthenticationType">
                <Select options={localizedKeyOptions(sshAuthenticationOptions, t)} />
              </Form.Item>
            </Col>
          )}
          {!isRdpConnection && effectiveSshAuthenticationType !== 'Password' && (
            <Col xs={24} md={12}>
              <Form.Item
                label={effectiveSshAuthenticationType === 'Ppk' ? t('drawer.ppkFile') : t('drawer.privateKeyPath')}
                name="sshPrivateKeyPath"
                rules={[{ required: true }]}
              >
                <Input placeholder={effectiveSshAuthenticationType === 'Ppk' ? '~/.ssh/server.ppk' : '~/.ssh/id_ed25519'} />
              </Form.Item>
            </Col>
          )}
          {!isRdpConnection && effectiveSshAuthenticationType === 'Certificate' && (
            <Col xs={24} md={12}>
              <Form.Item label={t('drawer.certificatePath')} name="sshCertificatePath" rules={[{ required: true }]}>
                <Input placeholder="~/.ssh/id_ed25519-cert.pub" />
              </Form.Item>
            </Col>
          )}
          {isRdpConnection && (
            <>
              <Col xs={24} md={12}>
                <Form.Item label={t('drawer.password')} name="password">
                  <Input.Password autoComplete="new-password" />
                </Form.Item>
              </Col>
              <Col xs={24} md={12}>
                <Form.Item label={t('drawer.savePasswordKeychain')} name="savePassword" valuePropName="checked">
                  <Checkbox>{t('drawer.savePassword')}</Checkbox>
                </Form.Item>
              </Col>
            </>
          )}
          {!isRdpConnection && (
            <>
              <Col xs={24} md={12}>
                <Form.Item
                  label={effectiveSshAuthenticationType === 'Password' ? t('drawer.sshPassword') : t('drawer.keyPassphrase')}
                  name="password"
                >
                  <Input.Password autoComplete="new-password" />
                </Form.Item>
              </Col>
              <Col xs={24} md={12}>
                <Form.Item
                  label={
                    effectiveSshAuthenticationType === 'Password'
                      ? t('drawer.saveSshPasswordKeychain')
                      : t('drawer.saveKeyPassphrase')
                  }
                  name="savePassword"
                  valuePropName="checked"
                >
                  <Checkbox>{effectiveSshAuthenticationType === 'Password' ? t('drawer.savePassword') : t('drawer.savePassphrase')}</Checkbox>
                </Form.Item>
              </Col>
            </>
          )}
          <Col xs={24} md={12}>
            <Form.Item label={t('common.group')} name="groupId">
              <Select
                allowClear
                options={groups.map((group) => ({ value: group.id, label: group.name }))}
              />
            </Form.Item>
          </Col>
          <Col xs={24} md={12}>
            <Form.Item label={t('drawer.favorite')} name="isFavorite" valuePropName="checked">
              <Switch checkedChildren={t('yesNo.yes')} unCheckedChildren={t('yesNo.no')} />
            </Form.Item>
          </Col>
          <Col span={24}>
            <Form.Item label={t('common.tags')} name="tags">
              <Select mode="tags" tokenSeparators={[',']} />
            </Form.Item>
          </Col>
          <Col span={24}>
            <Form.Item label={t('drawer.notes')} name="notes">
              <Input.TextArea rows={4} />
            </Form.Item>
          </Col>
        </Row>
      ),
    },
    {
      key: 'display',
      label: t('connection.display'),
      children: (
        <Space direction="vertical" size={16} className="full-width">
          <Row gutter={16}>
            <Col xs={24} md={12}>
              <Form.Item label={t('drawer.displayMode')} name={['displaySettings', 'displayMode']}>
                <Select options={localizedKeyOptions(displayModeOptions, t)} />
              </Form.Item>
            </Col>
            <Col xs={24} md={12}>
              <Form.Item label={t('drawer.resolutionMode')} name={['displaySettings', 'resolutionMode']}>
                <Select options={localizedKeyOptions(resolutionModeOptions, t)} />
              </Form.Item>
            </Col>
            {resolutionMode === 'Fixed' && (
              <>
                <Col xs={24} md={12}>
                  <Form.Item label={t('drawer.width')} name={['displaySettings', 'width']}>
                    <InputNumber className="full-width" min={640} max={10000} />
                  </Form.Item>
                </Col>
                <Col xs={24} md={12}>
                  <Form.Item label={t('drawer.height')} name={['displaySettings', 'height']}>
                    <InputNumber className="full-width" min={480} max={10000} />
                  </Form.Item>
                </Col>
              </>
            )}
          </Row>

          <div className="monitor-panel">
            <Space className="monitor-header" align="center" wrap>
              <Typography.Title level={5}>{t('drawer.monitors')}</Typography.Title>
              <Button icon={<ReloadOutlined />} onClick={onDetectMonitors}>
                {t('action.detectMonitors')}
              </Button>
            </Space>
            {monitors.length > 0 ? (
              <div className="monitor-list">
                {monitors.map((monitor) => (
                  <Checkbox
                    className="monitor-row"
                    key={monitor.id}
                    checked={selectedMonitorIds.includes(monitor.id)}
                    onChange={(event) => toggleMonitor(monitor.id, event.target.checked)}
                  >
                    {monitorLabel(monitor, t)}
                  </Checkbox>
                ))}
              </div>
            ) : (
              <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={t('drawer.noMonitorsDetected')} />
            )}

            <Space.Compact className="manual-monitor">
              <InputNumber
                min={0}
                placeholder={t('drawer.monitorId')}
                value={manualMonitorId}
                onChange={(value) => setManualMonitorId(typeof value === 'number' ? value : null)}
              />
              <Button onClick={addManualMonitor}>{t('action.add')}</Button>
            </Space.Compact>

            <div className="selected-order">
              <Typography.Text type="secondary">{t('drawer.selectedOrder')}</Typography.Text>
              <Space size={[6, 6]} wrap>
                {selectedMonitorIdsInOrder.length > 0 ? (
                  selectedMonitorIdsInOrder.map((id, index) => (
                    <Tag key={`${id}-${index}`} color="blue">
                      {t('monitor.selected', { index: index + 1, id })}
                    </Tag>
                  ))
                ) : (
                  <Tag>{t('common.none')}</Tag>
                )}
              </Space>
            </div>

            {monitorResult && !monitorResult.parsed && (
              <Alert
                type="warning"
                showIcon
                message={monitorResult.errorMessage ?? t('drawer.rawMonitorOutput')}
                description={<pre className="raw-output">{monitorResult.rawOutput || t('drawer.noMonitorsDetected')}</pre>}
              />
            )}
          </div>

          <Row gutter={[16, 8]}>
            <Col xs={24} md={12}>
              <Form.Item name={['displaySettings', 'enableClipboard']} valuePropName="checked">
                <Checkbox>{t('drawer.clipboard')}</Checkbox>
              </Form.Item>
            </Col>
            <Col xs={24} md={12}>
              <Form.Item name={['displaySettings', 'enableAudio']} valuePropName="checked">
                <Checkbox>{t('drawer.audio')}</Checkbox>
              </Form.Item>
            </Col>
            <Col xs={24} md={12}>
              <Form.Item name={['displaySettings', 'enableDriveRedirection']} valuePropName="checked">
                <Checkbox>{t('drawer.driveRedirection')}</Checkbox>
              </Form.Item>
            </Col>
            <Col xs={24} md={12}>
              <Form.Item name={['displaySettings', 'enableSmartSizing']} valuePropName="checked">
                <Checkbox>{t('drawer.smartSizing')}</Checkbox>
              </Form.Item>
            </Col>
            <Col xs={24} md={12}>
              <Form.Item name={['displaySettings', 'enableFullscreenFloatbar']} valuePropName="checked">
                <Checkbox>{t('drawer.fullscreenExitBar')}</Checkbox>
              </Form.Item>
            </Col>
          </Row>
        </Space>
      ),
    },
    {
      key: 'advanced',
      label: t('drawer.advanced'),
      children: (
        <Space direction="vertical" size={16} className="full-width">
          <Form.Item name={['displaySettings', 'ignoreCertificateWarning']} valuePropName="checked">
            <Checkbox>{t('drawer.ignoreCertificateWarning')}</Checkbox>
          </Form.Item>
          <Form.Item label={t('drawer.customFreeRdpArgs')} name={['displaySettings', 'customArguments']}>
            <Input placeholder="/bpp:32 /network:auto" />
          </Form.Item>
          <div className="command-box">
            <Space className="command-box-header">
              <Typography.Title level={5}>{t('drawer.commandPreview')}</Typography.Title>
              <Button icon={<CopyOutlined />} onClick={copyPreview}>
                {t('action.copyGeneratedCommand')}
              </Button>
            </Space>
            <Typography.Text code className="command-preview">
              {preview}
            </Typography.Text>
          </div>
        </Space>
      ),
    },
  ]
  const tabItems = isRdpConnection ? allTabItems : allTabItems.filter((item) => item.key === 'general')

  return (
    <Drawer
      title={connection ? t('connection.drawerEditTitle', { name: connection.name }) : t('connection.drawerNewTitle')}
      size="large"
      open={open}
      onClose={onClose}
      destroyOnHidden
      footer={
        <Space className="drawer-footer">
          {connection && (
            <>
              {isSavedRdpConnection ? (
                <>
                  <Button
                    type="primary"
                    icon={<PlayCircleOutlined />}
                    disabled={selectedMonitorModeBlocked}
                    onClick={() => onConnect?.()}
                  >
                    {t('action.connect')}
                  </Button>
                  <Button onClick={() => onConnect?.('Fullscreen')}>{t('action.connectFullscreen')}</Button>
                </>
              ) : (
                <Button type="primary" icon={<CodeOutlined />} onClick={onOpenSshTerminal}>
                  {t('action.sshTerminal')}
                </Button>
              )}
              <Button icon={<WifiOutlined />} onClick={onTestPort}>
                {t('action.testPort')}
              </Button>
              {isSavedRdpConnection && (
                <Button icon={<HistoryOutlined />} onClick={onShowLogs}>
                  {t('action.showLastLogs')}
                </Button>
              )}
            </>
          )}
          <Button onClick={onClose}>{t('action.cancel')}</Button>
          <Button type="primary" loading={saving} onClick={submit}>
            {t('action.save')}
          </Button>
        </Space>
      }
    >
      <Form form={form} layout="vertical" initialValues={defaultConnectionForm}>
        <Tabs items={tabItems} />
      </Form>
    </Drawer>
  )
}

function ScreenTitle({ title, subtitle, extra }: { title: string; subtitle: string; extra?: React.ReactNode }) {
  return (
    <div className="screen-title">
      <div>
        <Typography.Title level={2}>{title}</Typography.Title>
        <Typography.Text type="secondary">{subtitle}</Typography.Text>
      </div>
      {extra}
    </div>
  )
}

function connectionToForm(connection: Connection): UpsertConnectionRequest {
  const type = connection.type ?? 'Rdp'
  return {
    type,
    name: connection.name,
    host: connection.host,
    port: connection.port || defaultPortForType(type),
    domain: connection.domain ?? '',
    username: connection.username,
    sshAuthenticationType: connection.sshAuthenticationType ?? 'Password',
    sshPrivateKeyPath: connection.sshPrivateKeyPath ?? '',
    sshCertificatePath: connection.sshCertificatePath ?? '',
    groupId: connection.groupId ?? null,
    tags: connection.tags ?? [],
    notes: connection.notes ?? '',
    password: '',
    savePassword: Boolean(connection.credentialKey),
    isFavorite: connection.isFavorite,
    displaySettings: {
      ...defaultDisplaySettings,
      ...connection.displaySettings,
      selectedMonitorIds: connection.displaySettings.selectedMonitorIds ?? [],
    },
  }
}

function normalizeConnectionPayload(values: UpsertConnectionRequest): UpsertConnectionRequest {
  const type = values.type ?? 'Rdp'
  return {
    ...values,
    type,
    port: values.port || defaultPortForType(type),
    domain: type === 'Rdp' ? values.domain : '',
    sshAuthenticationType: type === 'Ssh' ? values.sshAuthenticationType ?? 'Password' : 'Password',
    sshPrivateKeyPath:
      type === 'Ssh' && values.sshAuthenticationType !== 'Password' ? values.sshPrivateKeyPath?.trim() ?? '' : '',
    sshCertificatePath:
      type === 'Ssh' && values.sshAuthenticationType === 'Certificate' ? values.sshCertificatePath?.trim() ?? '' : '',
    password: values.password ?? '',
    savePassword: values.savePassword ?? false,
    tags: values.tags ?? [],
    groupId: values.groupId ?? null,
    displaySettings: {
      ...defaultDisplaySettings,
      ...values.displaySettings,
      selectedMonitorIds: values.displaySettings?.selectedMonitorIds ?? [],
    },
  }
}

function buildCommandPreview(values: UpsertConnectionRequest | undefined, settings: AppSettings | null) {
  const form = normalizeConnectionPayload(values ?? defaultConnectionForm)
  if (form.type === 'Ssh') {
    const args = ['ssh']
    if (form.sshAuthenticationType === 'PrivateKey' || form.sshAuthenticationType === 'Certificate') {
      args.push('-i', form.sshPrivateKeyPath || 'KEY_PATH')
    }
    if (form.sshAuthenticationType === 'Certificate') {
      args.push('-o', `CertificateFile=${form.sshCertificatePath || 'CERT_PATH'}`)
    }
    if (form.sshAuthenticationType === 'Ppk') {
      args.push('# PPK is converted with puttygen before ssh', '-i', form.sshPrivateKeyPath || 'PPK_PATH')
    }
    args.push('-p', String(form.port || 22), '-l', form.username || 'USER', form.host || 'HOST')
    return args.join(' ')
  }

  if (settings?.platform === 'windows') {
    return buildWindowsNativeRdpPreview(form)
  }

  const binary =
    settings?.freeRdpBinaryName === 'custom'
      ? settings.customBinaryPath || 'custom-freerdp'
      : settings?.freeRdpBinaryName || 'auto'
  const display = form.displaySettings
  const args = [`/v:${form.host || 'HOST'}:${form.port || 3389}`, `/u:${form.username || 'USER'}`]
  if (form.domain) {
    args.push(`/d:${form.domain}`)
  }
  if (['Fullscreen', 'AllMonitors', 'SelectedMonitors'].includes(display.displayMode)) {
    args.push('/f')
    if (display.enableFullscreenFloatbar) {
      args.push('/floatbar:sticky:on,default:visible,show:fullscreen')
    }
  }
  if (['AllMonitors', 'SelectedMonitors'].includes(display.displayMode)) {
    args.push('/multimon')
  }
  if (display.displayMode === 'SelectedMonitors' && display.selectedMonitorIds.length > 0) {
    args.push(`/monitors:${display.selectedMonitorIds.join(',')}`)
  }
  if (display.displayMode === 'Span') {
    args.push('/span')
  }
  if (display.resolutionMode === 'Dynamic') {
    args.push('/dynamic-resolution')
  } else {
    args.push(`/w:${display.width}`, `/h:${display.height}`)
  }
  if (display.enableClipboard) {
    args.push('/clipboard:direction-to:all,files-to:all')
  }
  if (display.enableAudio) {
    args.push('/sound')
  }
  if (display.enableDriveRedirection) {
    args.push('+home-drive')
  }
  if (display.enableSmartSizing) {
    args.push('/smart-sizing')
  }
  if (display.ignoreCertificateWarning) {
    args.push('/cert:ignore')
  }
  if (display.customArguments) {
    args.push(display.customArguments)
  }
  return [binary, ...args].join(' ')
}

function buildWindowsNativeRdpPreview(form: UpsertConnectionRequest) {
  const fileName = `${sanitizeWindowsPreviewFileName(form.name || form.host || 'connection')}.rdp`
  const details = [`full address: ${form.host || 'HOST'}:${form.port || 3389}`]
  const display = form.displaySettings

  if (display.displayMode === 'AllMonitors') {
    details.push('use multimon: 1')
  }

  if (display.displayMode === 'SelectedMonitors' && display.selectedMonitorIds.length > 0) {
    details.push(`selectedmonitors: ${display.selectedMonitorIds.join(',')}`)
  }

  return `mstsc.exe "%TEMP%\\RdpManager\\${fileName}" (${details.join('; ')})`
}

function sanitizeWindowsPreviewFileName(value: string) {
  const invalidCharacters = new Set(['<', '>', ':', '"', '/', '\\', '|', '?', '*'])
  const sanitized = [...value]
    .map((character) => invalidCharacters.has(character) || character.charCodeAt(0) < 32 ? '_' : character)
    .join('')
    .trim()
  return sanitized || 'connection'
}

function monitorSortX(monitor: MonitorInfo) {
  return typeof monitor.x === 'number' ? monitor.x : Number.POSITIVE_INFINITY
}

function monitorSortY(monitor: MonitorInfo) {
  return typeof monitor.y === 'number' ? monitor.y : Number.POSITIVE_INFINITY
}

function compareMonitorCoordinate(left: number, right: number) {
  if (left === right) {
    return 0
  }

  return left < right ? -1 : 1
}

function compareMonitorsLeftToRight(left: MonitorInfo, right: MonitorInfo) {
  const xDelta = compareMonitorCoordinate(monitorSortX(left), monitorSortX(right))
  if (xDelta !== 0) {
    return xDelta
  }

  const yDelta = compareMonitorCoordinate(monitorSortY(left), monitorSortY(right))
  if (yDelta !== 0) {
    return yDelta
  }

  return left.id - right.id
}

function sortMonitorsLeftToRight(monitors: MonitorInfo[]) {
  return [...monitors].sort(compareMonitorsLeftToRight)
}

function sortMonitorIdsLeftToRight(ids: number[], monitors: MonitorInfo[]) {
  const monitorById = new Map(monitors.map((monitor) => [monitor.id, monitor]))
  return [...ids].sort((leftId, rightId) => {
    const left = monitorById.get(leftId) ?? createManualMonitor(leftId)
    const right = monitorById.get(rightId) ?? createManualMonitor(rightId)
    return compareMonitorsLeftToRight(left, right)
  })
}

function createManualMonitor(id: number): MonitorInfo {
  return { id, name: `Monitor ${id}`, width: null, height: null, x: null, y: null, isPrimary: null }
}

function monitorLabel(monitor: MonitorInfo, t: AppTranslator) {
  const dimensions = monitor.width && monitor.height ? ` - ${monitor.width}x${monitor.height}` : ''
  const primary = monitor.isPrimary ? t('monitor.primary') : ''
  return t('monitor.label', { id: monitor.id, name: monitor.name, dimensions, primary })
}

function displayModeLabel(mode: DisplayMode, t: AppTranslator) {
  const option = displayModeOptions.find((item) => item.value === mode)
  return option ? t(option.labelKey) : mode
}

function connectionTypeLabel(type: ConnectionType) {
  return connectionTypeOptions.find((item) => item.value === type)?.label ?? type
}

function sshAuthenticationLabel(type: SshAuthenticationType, t: AppTranslator) {
  const option = sshAuthenticationOptions.find((item) => item.value === type)
  return option ? t(option.labelKey) : type
}

function defaultPortForType(type: ConnectionType) {
  return type === 'Ssh' ? 22 : 3389
}

function statusColor(status: string) {
  if (status === 'Started' || status === 'Starting') {
    return 'blue'
  }
  if (status === 'Exited') {
    return 'green'
  }
  if (status === 'Failed') {
    return 'red'
  }
  return 'default'
}

function formatDate(value: string) {
  return new Intl.DateTimeFormat(undefined, {
    dateStyle: 'medium',
    timeStyle: 'short',
  }).format(new Date(value))
}

function terminalStatusColor(status: 'connecting' | 'connected' | 'closed' | 'error') {
  if (status === 'connected') {
    return 'green'
  }
  if (status === 'connecting') {
    return 'blue'
  }
  if (status === 'error') {
    return 'red'
  }
  return 'default'
}

function terminalStatusLabel(status: 'connecting' | 'connected' | 'closed' | 'error', t: AppTranslator) {
  switch (status) {
    case 'connecting':
      return t('terminal.connecting')
    case 'connected':
      return t('terminal.connected')
    case 'closed':
      return t('terminal.closed')
    case 'error':
      return t('terminal.error')
  }
}

function buildSshWebSocketUrl(apiBaseUrl: string, connectionId: string) {
  const url = new URL(apiBaseUrl)
  url.protocol = url.protocol === 'https:' ? 'wss:' : 'ws:'
  url.pathname = `/api/connections/${connectionId}/ssh/ws`
  url.search = ''
  url.hash = ''
  return url.toString()
}

const terminalEscapeCharacter = String.fromCharCode(27)
const terminalBellCharacter = String.fromCharCode(7)
const terminalOscSequencePattern = new RegExp(
  `${terminalEscapeCharacter}\\][^${terminalBellCharacter}]*(?:${terminalBellCharacter}|${terminalEscapeCharacter}\\\\)`,
  'g',
)
const terminalAnsiSequencePattern = new RegExp(`${terminalEscapeCharacter}\\[[0-?]*[ -/]*[@-~]`, 'g')

function appendTerminalOutput(current: string, value: string) {
  const normalized = value
    .replace(terminalOscSequencePattern, '')
    .replace(terminalAnsiSequencePattern, '')
    .replace(/\r\n/g, '\n')
    .replace(/\r/g, '\n')

  let next = current
  for (const char of normalized) {
    if (char === '\b') {
      if (next.length > 0 && !next.endsWith('\n')) {
        next = next.slice(0, -1)
      }
      continue
    }

    if (char === '\x7f') {
      continue
    }

    const code = char.charCodeAt(0)
    if (code < 32 && char !== '\n' && char !== '\t') {
      continue
    }

    next += char
  }

  return next
}

function terminalKeySequence(event: React.KeyboardEvent<HTMLDivElement>) {
  if (event.ctrlKey && event.key.length === 1) {
    const code = event.key.toUpperCase().charCodeAt(0) - 64
    if (code >= 1 && code <= 26) {
      return String.fromCharCode(code)
    }
  }

  switch (event.key) {
    case 'Enter':
      return '\r'
    case 'Backspace':
      return '\u007f'
    case 'Tab':
      return '\t'
    case 'Escape':
      return '\x1b'
    case 'ArrowUp':
      return '\x1b[A'
    case 'ArrowDown':
      return '\x1b[B'
    case 'ArrowRight':
      return '\x1b[C'
    case 'ArrowLeft':
      return '\x1b[D'
    case 'Home':
      return '\x1b[H'
    case 'End':
      return '\x1b[F'
    case 'Delete':
      return '\x1b[3~'
    case 'PageUp':
      return '\x1b[5~'
    case 'PageDown':
      return '\x1b[6~'
    default:
      return event.key.length === 1 ? event.key : null
  }
}

export default App
