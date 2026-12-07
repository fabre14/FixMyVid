"""Adapt the ONNX Model Zoo's opset 10 ESPCN for full video frames."""

import argparse
from pathlib import Path

import onnx
from onnx import helper


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()

    model = onnx.load(args.source)
    graph = model.graph
    expected_tail = ["Constant", "Reshape", "Transpose", "Constant", "Reshape"]
    if [node.op_type for node in graph.node[-5:]] != expected_tail:
        raise ValueError("Expected the ONNX Model Zoo ESPCN graph with fixed pixel shuffle")

    initializers = {item.name for item in graph.initializer}
    for item in list(graph.input):
        if item.name in initializers:
            graph.input.remove(item)

    # There is one output channel, so opset 10's DepthToSpace has the
    # same channel order as the original PyTorch pixel shuffle.
    convolution = graph.node[-6].output[0]
    del graph.node[-5:]
    graph.node.append(helper.make_node("DepthToSpace", [convolution], ["output"], blocksize=3))

    args.destination.mkdir(parents=True, exist_ok=True)
    for model_name, dynamic in [("espcn-onnx.onnx", True), ("espcn-openvino.onnx", False)]:
        for tensor, reference_size, suffix in [(graph.input[0], 224, ""), (graph.output[0], 672, "_3x")]:
            batch, channels, height, width = tensor.type.tensor_type.shape.dim
            batch.dim_value = channels.dim_value = 1
            if dynamic:
                height.dim_param, width.dim_param = "height" + suffix, "width" + suffix
            else:
                # FFmpeg's OpenVINO backend reads the static input port before
                # reshaping it to the real frame size (input_resizable=1).
                height.dim_value = width.dim_value = reference_size

        onnx.checker.check_model(model)
        onnx.save(model, args.destination / model_name)


if __name__ == "__main__":
    main()
