from ultralytics import YOLO

# Load a model
model = YOLO('../model/yolov9c-seg.pt')  # load a pretrained model (recommended for training)

# Train the model
results = model.train(data='../config/yolo.yaml', epochs=100, imgsz=640)
