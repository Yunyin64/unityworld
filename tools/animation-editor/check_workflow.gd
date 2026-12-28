extends SceneTree

func _initialize():
	call_deferred("run")

func run():
	assert(OS.get_user_data_dir().contains("unityworld-animation-verify"))
	var output = OS.get_environment("ANIMATION_VERIFY_ROOT")
	change_scene_to_file("res://scenes/home/test_home.tscn")
	await scene_changed
	current_scene.find_child("AnimationEditor", true, false).pressed.emit()
	await scene_changed
	var page = current_scene
	var files = page.find_child("Files", true, false)
	var clips = page.find_child("Clips", true, false)
	var takes = page.find_child("Takes", true, false)
	var generate = page.find_child("Generate", true, false)
	var timeline = page.find_child("Timeline", true, false)
	var info = page.find_child("FrameInfo", true, false)
	var status = page.find_child("Status", true, false)
	var finder = page.find_child("Finder", true, false)
	var play = page.find_child("Play", true, false)
	var source_dir = ProjectSettings.globalize_path("user://AnimationEditor/Sources")
	var clip_dir = ProjectSettings.globalize_path("user://AnimationEditor/Clips")
	assert(files.item_count == 0 and clips.item_count == 0 and generate.disabled)
	page.find_child("Sample", true, false).pressed.emit()
	assert(takes.item_count == 2 and info.text.contains("0 / 72"))
	takes.item_selected.emit(1)
	assert(info.text.contains("0 / 31"))
	takes.item_selected.emit(0)
	var raw = FileAccess.get_file_as_string(source_dir.path_join("SideViewSample.fbx"))
	var alternative = source_dir.path_join("02-24fps.FBX")
	var second_file = FileAccess.open(alternative, FileAccess.WRITE)
	second_file.store_string(raw.replace('"enum", "", "",6', '"enum", "", "",11'))
	second_file.close()
	page.find_child("Reload", true, false).pressed.emit()
	assert(files.item_count == 2)
	files.item_selected.emit(0)
	assert(info.text.contains("24 帧/秒"))
	files.item_selected.emit(1)
	assert(info.text.contains("30 帧/秒"))
	await process_frame
	var send = func(frame, last_frame, y):
		var click = InputEventMouseButton.new()
		click.button_index = MOUSE_BUTTON_LEFT
		click.pressed = true
		click.position = Vector2(14 + (timeline.size.x - 28) * frame / last_frame, y)
		timeline._gui_input(click)
		click.pressed = false
		timeline._gui_input(click)
	play.pressed.emit()
	await create_timer(1.15).timeout
	play.pressed.emit()
	assert(not info.text.begins_with("帧 0 /"))
	var paused = info.text
	await create_timer(0.15).timeout
	assert(paused == info.text)
	send.call(12, 72, 37)
	var camera_before = page.find_child("CameraInfo", true, false).text
	var drag = InputEventMouseButton.new()
	drag.button_index = MOUSE_BUTTON_LEFT
	drag.pressed = true
	finder.gui_input.emit(drag)
	var motion = InputEventMouseMotion.new()
	motion.relative = Vector2(25, 6)
	finder.gui_input.emit(motion)
	drag.pressed = false
	finder.gui_input.emit(drag)
	assert(info.text.contains("12 / 72") and page.find_child("CameraInfo", true, false).text != camera_before)
	await process_frame
	send.call(18, 72, 11)
	send.call(36, 72, 24)
	assert(page.find_child("RangeInfo", true, false).text.contains("18–36"))
	var descriptions = page.find_children("*", "FileDialog", true, false)
	descriptions[0].file_selected.emit(output.path_join("author-pack/standard/example.sleeve/part.json"))
	assert(status.text.begins_with("已替换"))
	for frame in [18, 27, 36]:
		send.call(frame, 72, 37)
		if DisplayServer.get_name() != "headless":
			await RenderingServer.frame_post_draw
			root.get_texture().get_image().save_png(output.path_join("source-%s.png" % frame))
	generate.pressed.emit()
	assert(clips.item_count == 1)
	generate.pressed.emit()
	assert(clips.item_count == 2)
	var clip_id = DirAccess.get_directories_at(clip_dir)[0]
	var sealed_file = clip_dir.path_join(clip_id).path_join("skeleton.json")
	# FBX 竖轴反向时仍能生成和回放文件，但整个人会落到画布外。检查实际导出的关节坐标。
	var exported = JSON.parse_string(FileAccess.get_file_as_string(sealed_file))
	var frame_area = Rect2(0, 0, exported.skeleton.width, exported.skeleton.height)
	var tracks = exported.animations.motion.bones
	for index in range(19):
		var head = tracks.face.translate[index]
		assert(frame_area.has_point(Vector2(head.x, -head.y)), "头部超出画幅，选段帧 %s" % index)
		for ankle in [tracks.bootFront.translate[index], tracks.bootBack.translate[index]]:
			assert(frame_area.has_point(Vector2(ankle.x, -ankle.y)), "足部超出画幅，选段帧 %s" % index)
			assert(head.y > ankle.y, "示例动作的头部应高于脚踝，选段帧 %s" % index)
	var checksum = FileAccess.get_sha256(sealed_file)
	clips.item_selected.emit(0)
	assert(info.text.contains("0 / 18") and generate.disabled)
	for frame in [0, 9, 18]:
		send.call(frame, 18, 37)
		assert(info.text.contains("%s / 18" % frame))
		if DisplayServer.get_name() != "headless":
			await RenderingServer.frame_post_draw
			root.get_texture().get_image().save_png(output.path_join("result-%s.png" % (frame + 18)))
	assert(FileAccess.get_sha256(sealed_file) == checksum)
	files.item_selected.emit(1)
	assert(info.text.contains("0 / 72"))
	send.call(12, 72, 24)
	send.call(12, 72, 11)
	generate.pressed.emit()
	assert(clips.item_count == 3)
	var one_frame_id = ""
	for id in DirAccess.get_directories_at(clip_dir):
		var entry = JSON.parse_string(FileAccess.get_file_as_string(clip_dir.path_join(id).path_join("clip.json")))
		if entry.Times.size() == 1:
			one_frame_id = id
	assert(not one_frame_id.is_empty())
	DirAccess.remove_absolute(source_dir.path_join("SideViewSample.fbx"))
	DirAccess.remove_absolute(alternative)
	page.find_child("BackHome", true, false).pressed.emit()
	await scene_changed
	current_scene.find_child("AnimationEditor", true, false).pressed.emit()
	await scene_changed
	assert(current_scene.find_child("Files", true, false).item_count == 0)
	assert(current_scene.find_child("Clips", true, false).item_count == 3)
	current_scene.find_child("Clips", true, false).item_selected.emit(0)
	assert(not current_scene.find_child("FrameInfo", true, false).text.is_empty())
	var bad = source_dir.path_join("missing-wrist.fbx")
	var bad_file = FileAccess.open(bad, FileAccess.WRITE)
	bad_file.store_string(raw.replace("Model::Hand_R", "Model::Unmapped"))
	bad_file.close()
	current_scene.find_child("Reload", true, false).pressed.emit()
	current_scene.find_child("Files", true, false).item_selected.emit(0)
	assert(current_scene.find_child("Status", true, false).text.contains("Hand_R"))
	assert(current_scene.find_child("Generate", true, false).disabled)
	var mapping = FileAccess.open(source_dir.path_join("missing-wrist.joints.json"), FileAccess.WRITE)
	mapping.store_string('{"Hand_R":"Unmapped"}')
	mapping.close()
	current_scene.find_child("Files", true, false).item_selected.emit(0)
	assert(not current_scene.find_child("Generate", true, false).disabled)
	var corrupted = FileAccess.open(source_dir.path_join("corrupted.fbx"), FileAccess.WRITE)
	corrupted.store_string("invalid FBX")
	corrupted.close()
	current_scene.find_child("Reload", true, false).pressed.emit()
	current_scene.find_child("Files", true, false).item_selected.emit(0)
	assert(current_scene.find_child("Status", true, false).text.contains("corrupted.fbx"))
	assert(current_scene.find_child("Generate", true, false).disabled)
	current_scene.find_child("Files", true, false).item_selected.emit(1)
	assert(not current_scene.find_child("Generate", true, false).disabled)
	current_scene.find_child("Clips", true, false).item_selected.emit(0)
	assert(current_scene.find_child("FrameInfo", true, false).text != "—")
	var isolated_clip = clip_dir.path_join(clip_id)
	var broken_clip = clip_dir.path_join("broken-clip")
	assert(DirAccess.make_dir_absolute(broken_clip) == OK)
	for file in ["clip.json", "skeleton.json", "skeleton.atlas"]:
		assert(DirAccess.copy_absolute(isolated_clip.path_join(file), broken_clip.path_join(file)) == OK)
	current_scene.find_child("Reload", true, false).pressed.emit()
	var final_list = current_scene.find_child("Clips", true, false)
	final_list.item_selected.emit(0)
	assert(current_scene.find_child("Status", true, false).text.contains("part-0.png"))
	final_list.item_selected.emit(1)
	assert(current_scene.find_child("FrameInfo", true, false).text != "—")
	print("ANIMATION_EDITOR_CONTRACT_OK")
	quit()
