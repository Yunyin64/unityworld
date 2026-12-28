extends SceneTree

# 与窗口等大的独立渲染视口。Godot 用注入的鼠标事件坐标计算落点，保留完整 GUI 命中与拖放。
func _initialize() -> void:
    start.call_deferred()

func start() -> void:
    if "--check-tutorial-combat" in OS.get_cmdline_user_args():
        # 教程由首页正式切场景，只有打开紫府时才需要独立的拖放视口。
        node_added.connect(on_tutorial_window)
        change_scene_to_file("res://scenes/home/test_home.tscn")
        return
    var surface := attach_surface(root)
    await process_frame
    surface.add_child(load("res://scenes/home/test_home.tscn").instantiate())

func on_tutorial_window(node: Node) -> void:
    if node.scene_file_path == "res://scenes/loadout/player_card_loadout.tscn":
        mount_panel.call_deferred(node)

func mount_panel(overlay: Control) -> void:
    var surface := attach_surface(overlay)
    surface.transparent_bg = true
    overlay.get_node("Window").reparent(surface, false)
    print("TUTORIAL_LOADOUT_SURFACE ", surface.size)

func attach_surface(parent: Node) -> SubViewport:
    var surface := SubViewport.new()
    surface.name = "LoadoutCheckSurface"
    surface.size = root.size
    surface.render_target_update_mode = SubViewport.UPDATE_ALWAYS
    parent.add_child(surface)
    surface.notify_mouse_entered()
    var screen := TextureRect.new()
    screen.mouse_filter = Control.MOUSE_FILTER_IGNORE
    screen.texture = surface.get_texture()
    screen.size = root.size
    parent.add_child(screen)
    if screen.texture.get_size() != root.get_texture().get_size():
        push_error("配装验收的实际渲染尺寸与窗口不符")
        quit(1)
        return
    return surface
